using TravelCompanion.Shared;

namespace TravelCompanion.Shared.Dtos;

public sealed record RecommendationDto(
    Guid Id,
    Guid DestinationId,
    string Title,
    string Category,
    string Neighborhood,
    string Description,
    IReadOnlyList<string> Tags,
    string PriceLevel,
    decimal Latitude,
    decimal Longitude,
    int SuggestedDurationMinutes,
    double? Rating,
    string? OpeningHours,
    ContentAccessLevel AccessLevel,
    IReadOnlyList<Guid> PackageIds,
    decimal? DistanceKm)
{
    // Only the authenticated detail endpoint resolves the current user's preference.
    public bool? IsFavorite { get; init; }
    // Only the authorized detail endpoint provides a revision for a YUKU photo.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? PhotoVersion { get; init; }
    public string Provider { get; init; } = "YUKU";
    public string? CitySlug { get; init; }
    // The provider locality is separate from the complete, localized address.
    public string? Locality { get; init; }
    public DateOnly? EditorialReviewedOn { get; init; }
    public string? SourceUrl { get; init; }
    public string? ProviderPlaceId { get; init; }
    public string? Attribution { get; init; }
    public string? ExtraDescription { get; init; }
    public string? RefinedType { get; init; }
    public string? ReservationInstructions { get; init; }
    public string? OriginalPrice { get; init; }
    public bool IsPriceKnown { get; init; } = true;
    public string? RatingSource { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string SelectionKey => Id != Guid.Empty ? Id.ToString("N") : $"{Provider}:{ProviderPlaceId}";
    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayDescription => string.IsNullOrWhiteSpace(ExtraDescription) ? Description : $"{Description}\n\n{ExtraDescription}";
}

public sealed record PlaceSearchRequest(
    string Query,
    decimal? Latitude = null,
    decimal? Longitude = null,
    string? City = null,
    bool IncludeGoogle = false);

public enum PlaceAutocompleteMode
{
    Hotel,
    Place
}

public sealed record PlaceAutocompleteRequest(
    string Query,
    string? City,
    string SessionToken,
    string? Locale = null,
    PlaceAutocompleteMode Mode = PlaceAutocompleteMode.Hotel,
    IReadOnlyList<string>? Cities = null)
{
    public const int MaxCities = 8;
    public bool AllJapan { get; init; }
    public bool GoogleOnly { get; init; }
}
public sealed record PlaceSuggestionDto(
    string PlaceId,
    string Name,
    string Address,
    string Provider = "Google",
    Guid? RecommendationId = null,
    decimal? Latitude = null,
    decimal? Longitude = null,
    string? City = null);
public sealed record PlaceDetailsRequest(string PlaceId, string SessionToken, string? Locale = null)
{
    public bool ForActivity { get; init; }
}

public sealed record RecommendationTagDto(
    string Tag,
    string DisplayName,
    IReadOnlyList<string> Aliases,
    int RecommendationCount,
    bool IsCategory);
