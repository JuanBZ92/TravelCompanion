using System.Globalization;
using System.Text;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Shared;

public static class CatalogSearch
{
    public static IReadOnlyList<PlaceSuggestionDto> Suggest(
        IEnumerable<RecommendationDto> catalog, string query, IReadOnlyList<string> cities, PlaceAutocompleteMode mode)
    {
        static bool Contains(string value, string term) =>
            CultureInfo.InvariantCulture.CompareInfo.IndexOf(value, term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

        var score = CreateFieldScorer(query);
        var ranked = catalog
            .Where(item => item.Id != Guid.Empty && (mode != PlaceAutocompleteMode.Hotel
                || Contains(item.Category, "hotel")
                || item.Tags.Any(tag => Contains(tag, "hotel") || Contains(tag, "alojamiento"))))
            .Where(item => cities.Count == 0 || cities.Any(city => Contains(item.Neighborhood, city)))
            .Select(item => new
            {
                Item = item,
                Score = score(item.Title,
                    $"{item.Neighborhood} {item.Category} {item.RefinedType} {string.Join(' ', item.Tags)}",
                    item.DisplayDescription)
            })
            .Where(candidate => candidate.Score > 0)
            .OrderByDescending(candidate => candidate.Score)
            .ThenBy(candidate => candidate.Item.Title)
            .Select(candidate => candidate.Item)
            .ToList();

        return cities.DefaultIfEmpty().SelectMany(city => ranked
                .Where(item => city is null || Contains(item.Neighborhood, city))
                .Take(cities.Count > 1 ? 4 : 8)
                .Select(item => new PlaceSuggestionDto($"yuku:{item.Id:N}", item.Title, item.Neighborhood,
                    "YUKU", item.Id, item.Latitude, item.Longitude, city)))
            .DistinctBy(item => item.PlaceId).ToList();
    }

    public static Func<string, string, string, int> CreateFieldScorer(string query)
    {
        var normalizedScorer = CreateNormalizedFieldScorer(query);
        return (titleValue, metadataValue, descriptionValue) =>
            normalizedScorer(
                Normalize(titleValue),
                Normalize(metadataValue),
                Normalize(descriptionValue));
    }

    public static Func<string, string, string, int> CreateNormalizedFieldScorer(string query)
    {
        var words = Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return (normalizedTitle, normalizedMetadata, normalizedDescription) =>
        {
            if (words.Length == 0 || words.Any(word =>
                    !normalizedTitle.Contains(word, StringComparison.Ordinal)
                    && !normalizedMetadata.Contains(word, StringComparison.Ordinal)
                    && !normalizedDescription.Contains(word, StringComparison.Ordinal)))
            {
                return 0;
            }

            return words.Sum(word => normalizedTitle.Contains(word, StringComparison.Ordinal)
                ? 100
                : normalizedMetadata.Contains(word, StringComparison.Ordinal) ? 20 : 1);
        };
    }

    public static string Normalize(string value) => new string((value ?? string.Empty)
            .Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            .ToArray())
        .Normalize(NormalizationForm.FormC)
        .ToLowerInvariant();
}
