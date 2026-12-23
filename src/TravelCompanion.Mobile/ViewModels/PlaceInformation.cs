using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed record PlaceField(string Heading, string Value);
public sealed record PlaceFactRow(PlaceField Left, PlaceField? Right)
{
    public bool HasRight => Right is not null;
}

public sealed record PlaceInformation(string Category, IReadOnlyList<PlaceFactRow> Facts,
    IReadOnlyList<PlaceField> Sections, string Credit, string Review)
{
    public bool HasFacts => Facts.Count > 0;
    public bool HasCredit => Credit.Length > 0;
    public bool HasReview => Review.Length > 0;

    public static PlaceInformation From(RecommendationDto place)
    {
        var text = LocalizationResourceManager.Instance;
        var yuku = place.Provider.Equals("YUKU", StringComparison.OrdinalIgnoreCase);
        var category = place.Category.Trim().ToLowerInvariant();
        var type = category is "food" or "culture" or "nature" or "shopping" or "nightlife"
            ? text[$"PlannerInterest_{category}"] : place.Category;
        var heading = string.Join(" · ", new[] { type, place.RefinedType }
            .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));
        var facts = new List<PlaceField>();
        var sections = new List<PlaceField>();
        if (Price(place) is { Length: > 0 } price)
            facts.Add(new(text[category is "culture" or "nature" ? "PlaceAdmission" : "PlacePrice"], price));
        if (place.SuggestedDurationMinutes > 0)
            facts.Add(new(text["AssistantGuidedDuration"], $"{place.SuggestedDurationMinutes} min"));
        if (!string.IsNullOrWhiteSpace(place.OpeningHours))
            facts.Add(new(text["PlaceHours"], place.OpeningHours));
        if (place.Rating is > 0 and var rating)
            facts.Add(new(text["PlaceRating"], $"{rating:0.0} {place.RatingSource}".TrimEnd()));
        if (place.Tags.Contains("reserva", StringComparer.OrdinalIgnoreCase))
            facts.Add(new(text["DayActivityReservation"], text["PlaceBookingRequired"]));

        // The catalog stores editorial prose. An explicit label in that prose is
        // the only evidence for a recommended time or dish.
        var note = new List<string>();
        foreach (var line in place.DisplayDescription.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var split = line.IndexOf(':');
            var key = split <= 0 || !yuku ? null : line[..split].Trim().ToLowerInvariant() switch
            {
                "mejor hora" or "best time" => "PlaceBestTime",
                "qué pedir" or "what to order" => "PlaceWhatToOrder",
                "cómo entrar" or "how to get in" => "PlaceHowToEnter",
                _ => null
            };
            if (key is null) { note.Add(line); continue; }
            var value = line[(split + 1)..].Trim();
            if (value.Length > 0)
                (key == "PlaceBestTime" ? facts : sections).Add(new(text[key], value));
        }
        if (note.Count > 0)
            sections.Insert(0, new(text[yuku ? "BookingYukuNote" : "UxExperienceAbout"], string.Join("\n", note)));
        if (!string.IsNullOrWhiteSpace(place.ReservationInstructions))
            sections.Add(new(text["PlaceBookingInfo"], place.ReservationInstructions));
        var review = yuku ? place.EditorialReviewedOn is { } reviewed
            ? string.Format(text[EditorialReviewPolicy.NeedsReview(reviewed, DateOnly.FromDateTime(DateTime.UtcNow))
                ? "EditorialStale" : "EditorialReviewed"], reviewed)
            : text["EditorialPending"] : "";
        var credit = !string.IsNullOrWhiteSpace(place.Attribution) ? place.Attribution : yuku ? "YUKU JAPAN" : place.Provider;
        return new(heading, facts.Chunk(2).Select(pair => new PlaceFactRow(pair[0], pair.ElementAtOrDefault(1))).ToArray(),
            sections, credit, review);
    }

    private static string? Price(RecommendationDto place)
    {
        if (!place.IsPriceKnown) return null;
        if (!string.IsNullOrWhiteSpace(place.OriginalPrice)) return place.OriginalPrice.Trim();
        if (string.IsNullOrWhiteSpace(place.PriceLevel)) return null;
        var text = LocalizationResourceManager.Instance;
        return RecommendationPriceFormatter.Format(place.PriceLevel) switch
        {
            "Gratis" => text["AssistantFreeCost"],
            "Bajo" => text["AssistantLowCost"],
            "Medio" => text["AssistantMediumCost"],
            "Alto" => text["AssistantHighCost"],
            _ => place.PriceLevel.Trim()
        };
    }
}
