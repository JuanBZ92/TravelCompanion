using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

internal static class MapPlaceText
{
    internal static string Description(RecommendationDto? place, string displayType)
    {
        if (place is null) return string.Empty;
        // Catalog copy can be Spanish even in an English session. Compare
        // category identities before reserving space for the description.
        var category = CategoryKey(place.RefinedType) ?? CategoryKey(place.Category);
        var repeated = new[] { place.Title, place.Category, place.RefinedType, displayType }
            .Select(CanonicalText).ToHashSet();
        return string.Join("\n\n", new[] { place.Description, place.ExtraDescription }
            .Where(text => !string.IsNullOrWhiteSpace(text)
                && (category is null || CategoryKey(text) != category) && repeated.Add(CanonicalText(text)))
            .Select(text => text!.Trim()));
    }

    private static string CanonicalText(string? value) =>
        CatalogSearch.Normalize(value?.Trim().TrimEnd('.', '!', '…') ?? string.Empty);

    internal static string? CategoryKey(string? category) => CanonicalText(category) switch
    {
        "temple" or "templo" or "temples" => "KyotoFreeTemple",
        "shrine" or "santuario" => "KyotoFreeShrine",
        "museum" or "museo" => "KyotoFreeMuseum",
        "garden" or "jardin" => "KyotoFreeGarden",
        "park" or "parque" => "KyotoFreePark",
        "cafe" or "cafeteria" or "coffee" => "KyotoFreeCafe",
        "restaurant" or "restaurante" => "KyotoFreeRestaurant",
        "market" or "mercado" => "KyotoFreeMarket",
        "walk" or "paseo" => "KyotoFreeWalk",
        "viewpoint" or "mirador" => "KyotoFreeViewpoint",
        "attraction" or "atraccion" or "sightseeing" => "KyotoFreeAttraction",
        "history" or "historia" => "KyotoFreeHistory",
        "district" or "neighborhood" or "barrio" => "KyotoFreeDistrict",
        "culture" or "cultura" => "AssistantGuidedCulture",
        "food" or "comida" or "gastronomia" => "AssistantGuidedFood",
        "nature" or "naturaleza" => "AssistantGuidedNature",
        "shopping" or "compras" => "AssistantGuidedShopping",
        "nightlife" or "vida nocturna" => "AssistantGuidedNightlife",
        _ => null
    };
}
