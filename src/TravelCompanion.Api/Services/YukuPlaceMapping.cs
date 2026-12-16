using TravelCompanion.Api.Models;
using static TravelCompanion.Api.Services.YukuJapanRecommendationImportService;

namespace TravelCompanion.Api.Services;

public sealed record YukuCatalogItem(string GooglePlaceId, string Name, string City, string Kind,
    decimal Lat, decimal Lng, string[]? Tags = null, string? FoodType = null, string? FoodTypeEn = null,
    string? Note = null, string? NoteEn = null, string? ReservationLabel = null, string? ReservationLabelEn = null,
    string? PriceApprox = null, bool NeedsReservation = false, double? Rating = null, int? Confidence = null,
    string? Zone = null, bool Free = false);

internal static class YukuPlaceMapping
{
    internal static void Apply(Recommendation row, YukuCatalogItem item)
    {
        var type = item.FoodType ?? item.Kind;
        row.IsCatalogArchived = false;
        row.IsFreePreview = item.Free;
        row.ProviderPlaceId = item.GooglePlaceId;
        row.Title = item.Name.Trim();
        row.Category = item.Kind switch
        {
            "hotel" => "Hotel",
            "market" or "shop" => "Shopping",
            "bar" => "Nightlife",
            "place" => InferCategory(type) is "Nature" ? "Nature" : "Culture",
            _ => "Food"
        };
        row.CitySlug = RecommendationCitySlug.FromCity(item.City);
        row.Neighborhood = string.IsNullOrWhiteSpace(item.Zone) ? $"{item.City}, Japan" : $"{item.City}, {item.Zone}, Japan";
        row.Latitude = decimal.Round(item.Lat, 6);
        row.Longitude = decimal.Round(item.Lng, 6);
        row.Description = string.IsNullOrWhiteSpace(item.Note) ? type : item.Note;
        row.DescriptionEn = item.NoteEn;
        row.ExtraDescription = row.ExtraDescriptionEn = null;
        row.RefinedType = item.FoodType;
        row.RefinedTypeEn = item.FoodTypeEn;
        row.ReservationInstructions = item.ReservationLabel;
        row.ReservationInstructionsEn = item.ReservationLabelEn;
        row.OriginalPrice = item.PriceApprox;
        row.IsPriceKnown = !string.IsNullOrWhiteSpace(item.PriceApprox);
        row.PriceLevel = InferPriceLevel(item.PriceApprox ?? "", []);
        row.SuggestedDurationMinutes = InferDurationMinutes(type);
        row.Rating = item.Rating;
        row.VerificationConfidence = item.Confidence;
        row.SourceName = "YUKU Japan Curador";
        row.SourceUrl = $"https://www.google.com/maps/search/?api=1&query={row.ProviderPlaceId}&query_place_id={row.ProviderPlaceId}";
        var tags = (item.Tags ?? []).Append(item.Kind)
            .Concat(item.NeedsReservation ? ["reserva"] : Array.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (!row.Tags.SequenceEqual(tags)) row.Tags = tags;
    }
}
