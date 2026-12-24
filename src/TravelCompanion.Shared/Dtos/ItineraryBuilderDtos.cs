using System.ComponentModel.DataAnnotations;

namespace TravelCompanion.Shared.Dtos;

public sealed record BuilderTripSetupSegmentDto(
    [param: Required, MaxLength(120)] string City,
    DateOnly StartsOn,
    DateOnly EndsOn,
    [param: MaxLength(180)] string? HotelName = null,
    [param: MaxLength(300)] string? HotelAddress = null,
    decimal? HotelLatitude = null,
    decimal? HotelLongitude = null,
    [param: MaxLength(160)] string? HotelPlaceId = null,
    [param: MaxLength(24)] string? TransportToNextCity = null,
    TimeOnly? TransferDeparture = null,
    TimeOnly? TransferArrival = null)
{
    [MaxLength(120)] public string? District { get; init; }
    [MaxLength(120)] public string? Prefecture { get; init; }
    public TimeOnly? HotelCheckIn { get; init; }
}

public sealed record BuilderTripSetupDto(
    bool IsConfigured,
    Guid? TripId,
    int Revision,
    DateOnly? ArrivalDate,
    DateOnly? DepartureDate,
    string Destination,
    string TimeZoneId,
    IReadOnlyList<BuilderTripSetupSegmentDto> Segments,
    IReadOnlyList<DateOnly>? AffectedDates = null,
    TripScheduleDto? Schedule = null,
    TrialAccessStatusDto? TrialAccess = null);

public sealed record SaveBuilderTripSetupRequest(
    DateOnly ArrivalDate,
    DateOnly DepartureDate,
    [param: MaxLength(120)] string TimeZoneId,
    int ExpectedRevision,
    IReadOnlyList<BuilderTripSetupSegmentDto> Segments,
    Guid? OperationId = null);

public sealed record DeleteBuilderTripSetupRequest(
    Guid TripId,
    int ExpectedRevision);

public sealed record ItineraryItemMutationRequest(
    Guid? RecommendationId,
    [param: MaxLength(160)] string? GooglePlaceId,
    [param: Required, MaxLength(160)] string Title,
    DateOnly Date,
    [param: Required, MaxLength(32)] string PeriodKey,
    bool UseExactTime,
    TimeOnly? StartsAt,
    TimeOnly? EndsAt,
    [param: MaxLength(120)] string? City,
    [param: MaxLength(160)] string? LocationName,
    [param: MaxLength(300)] string? Address,
    [param: MaxLength(2000)] string? Notes,
    decimal? Latitude,
    decimal? Longitude,
    int ExpectedRevision,
    [param: Required, MaxLength(80)] string IdempotencyKey,
    bool ConfirmOverlap = false,
    ItineraryFlexibility Flexibility = ItineraryFlexibility.Flexible,
    int? DurationMinutes = null,
    bool? ReminderEnabled = null,
    [param: MaxLength(128)] string? TimeZoneId = null,
    bool PreservePersonalNotes = false,
    [param: MaxLength(120)] string? TransferDestinationCity = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    bool? IsPersonalReservation = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    [param: MaxLength(TravelerReservationPolicy.MaxCodeLength)] string? ConfirmationCode = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ExpectedTripId { get; init; }
}

public sealed record ItineraryItemMutationResponse(
    bool Success,
    string Message,
    int Revision,
    ScheduleItemDto? Item = null,
    bool HasOverlap = false,
    Guid? DeletedItemId = null)
{
    public int? CreationRevision { get; init; }
}
