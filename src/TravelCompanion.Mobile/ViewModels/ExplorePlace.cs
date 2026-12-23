using System.Globalization;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed record ExplorePlace(string Key, int Number, decimal Latitude, decimal Longitude,
    bool Locked, string Title, bool Saved, RecommendationDto? Place = null, FreeMapMarkerDto? Marker = null)
{
    public string Index => Number.ToString("00", CultureInfo.InvariantCulture);
    public bool CanSave => !Locked && Place is { Id: var id } && id != Guid.Empty;
    public string Meta => Locked ? LocalizationResourceManager.Instance["UxLockedPlace"]
        : string.Join(" · ", new[] { Place?.Category, Place?.Neighborhood, Place?.Attribution }
            .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct());
    public string SaveDescription => LocalizationResourceManager.Instance[Saved ? "PlaceRemoveFavorite" : "PlaceAddFavorite"];
    public string AccessibleName => $"{Index}. {Title}. {Meta}";
}

public sealed record ExploreCity(string Slug, string Name, int? Count)
{
    public int? FreeCount { get; init; }
    public string? Cover => Slug is "tokyo" or "kyoto" or "osaka" ? $"rev_{Slug}.jpg" : null;
    public string Japanese => Slug switch { "tokyo" => "東京", "kyoto" => "京都", "osaka" => "大阪", _ => "" };
    public string CountText => Count is { } count ? ExploreCatalog.CountText(count)
        + (FreeCount is { } free ? ", " + string.Format(LocalizationResourceManager.Instance["MapFreeCount"], free) : "") : "";
    public string AccessibleName => $"{Name}. {CountText}";
}

internal enum ExploreFilter { All, Saved, Free, Food, Tea, Walk }

internal static class ExploreCatalog
{
    internal static string CountText(int count) => count == 1
        ? LocalizationResourceManager.Instance["ExploreOne"]
        : string.Format(LocalizationResourceManager.Instance["ExploreMany"], count);

    internal static string Slug(string? city) => CatalogSearch.Normalize(city?.Split(',')[0].Trim() ?? "") switch
    {
        "tokio" or "東京" => "tokyo",
        "kioto" or "京都" => "kyoto",
        "大阪" => "osaka",
        var name => name.Replace(' ', '-')
    };

    internal static string CityOf(RecommendationDto place) =>
        Slug(string.IsNullOrWhiteSpace(place.CitySlug) ? place.Neighborhood : place.CitySlug);

    public static IReadOnlyList<ExploreCity> Cities(IEnumerable<RecommendationDto> catalog) =>
        catalog.Where(p => p.Id != Guid.Empty).DistinctBy(p => p.SelectionKey)
            .GroupBy(CityOf)
            .OrderBy(g => g.Key switch { "tokyo" => 0, "kyoto" => 1, "osaka" => 2, _ => 3 })
            .ThenBy(g => g.Key)
            .Select(g => new ExploreCity(g.Key, g.Key.Length == 0 ? LocalizationResourceManager.Instance["ExploreOther"]
                : CultureInfo.CurrentCulture.TextInfo.ToTitleCase(g.Key.Replace('-', ' ')), g.Count())).ToArray();

    public static IReadOnlyList<ExplorePlace> Preview(FreeMapPreviewDto? preview, string slug, IReadOnlySet<Guid> saved)
    {
        if (preview is null || preview.City.Slug != slug) return [];
        return preview.Markers.DistinctBy(m => m.MarkerKey).Select((m, i) =>
        {
            // A locked marker can contribute only a position and an opaque key.
            if (m.Access != FreeMapMarkerAccess.Unlocked || m.Recommendation is not { } place)
                return new ExplorePlace(m.MarkerKey, i + 1, m.Latitude, m.Longitude, true,
                    LocalizationResourceManager.Instance["ExplorePassPlace"], false);
            return new ExplorePlace(m.MarkerKey, i + 1, m.Latitude, m.Longitude, false, place.Title,
                saved.Contains(place.Id), place, m);
        }).ToArray();
    }

    public static IReadOnlyList<ExplorePlace> Paid(IEnumerable<RecommendationDto> catalog, string slug,
        IReadOnlySet<Guid> saved, bool external = false) =>
        catalog.Where(p => external ? p.Id == Guid.Empty : p.Id != Guid.Empty && CityOf(p) == slug)
            .DistinctBy(p => p.SelectionKey)
            .Select((p, i) => new ExplorePlace(p.SelectionKey, i + 1, p.Latitude, p.Longitude,
                false, p.Title, saved.Contains(p.Id), p)).ToArray();

    public static IReadOnlyList<ExplorePlace> Filter(IReadOnlyList<ExplorePlace> all, ExploreFilter filter, string? query)
    {
        if (filter == ExploreFilter.All && string.IsNullOrWhiteSpace(query)) return all;
        var score = string.IsNullOrWhiteSpace(query) ? null : CatalogSearch.CreateFieldScorer(query.Trim());
        return all.Where(row =>
        {
            if (row.Locked || row.Place is not { } p) return false;
            var metadata = $"{p.Category} {p.RefinedType} {string.Join(' ', p.Tags)}";
            if (score != null && score(p.Title, $"{p.Neighborhood} {metadata}", p.DisplayDescription) <= 0) return false;
            return filter switch
            {
                ExploreFilter.Saved => row.Saved,
                ExploreFilter.Food or ExploreFilter.Tea or ExploreFilter.Walk => Category(metadata) == filter,
                _ => true
            };
        }).ToArray();
    }

    internal static ExploreFilter Category(RecommendationDto place) =>
        Category($"{place.Category} {place.RefinedType} {string.Join(' ', place.Tags)}");

    private static ExploreFilter Category(string metadata)
    {
        var words = CatalogSearch.Normalize(metadata).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Any(s => s is "cafe" or "tea" or "te" or "coffee" or "matcha" or "cafeteria" or "kissaten"))
            return ExploreFilter.Tea;
        if (words.Any(s => s is "food" or "comer" or "comida" or "restaurant" or "restaurante" or "ramen"
            or "bar" or "sushi" or "gastronomia" or "izakaya" or "dining" or "gastronomy")) return ExploreFilter.Food;
        if (words.Any(s => s is "paseo" or "pasear" or "parque" or "museo" or "templo" or "santuario" or "garden"
            or "walk" or "park" or "temple" or "museum" or "shrine" or "jardin" or "sightseeing" or "cultura" or "culture"))
            return ExploreFilter.Walk;
        return ExploreFilter.All;
    }
}
