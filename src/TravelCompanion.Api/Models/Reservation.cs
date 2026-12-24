using TravelCompanion.Shared;

namespace TravelCompanion.Api.Models;

public sealed class Reservation
{
    public Guid Id { get; set; }
    public Guid? ClientMutationId { get; set; }
    public string? ExternalId { get; set; }
    public Guid TripId { get; set; }
    public Trip? Trip { get; set; }
    public Guid? TripDayBlockId { get; set; }
    public TripDayBlock? TripDayBlock { get; set; }
    public Guid? RecommendationId { get; set; }
    public Recommendation? Recommendation { get; set; }
    public string? CuratedNotes { get; set; }
    public string? CuratedNotesEn { get; set; }

    public void CapturePlace(Recommendation? place)
    {
        RecommendationId = place?.Id;
        ProviderPlaceId = place?.ProviderPlaceId;
        Latitude = place?.Latitude;
        Longitude = place?.Longitude;
        CuratedNotes = place?.Description;
        CuratedNotesEn = place?.DescriptionEn;
    }
    public ReservationType Type { get; set; } = ReservationType.Event;
    public ScheduleItemKind PlanningKind { get; set; } = ScheduleItemKind.ManualEvent;
    public ItineraryItemOwner Owner { get; set; } = ItineraryItemOwner.Yuku;
    public ItineraryItemSource ItemSource { get; set; } = ItineraryItemSource.Manual;
    public ItineraryTimePrecision TimePrecision { get; set; } = ItineraryTimePrecision.Exact;
    public bool? ReminderEnabled { get; set; }
    public DateTimeOffset? ReminderAtUtc { get; set; }
    public ItineraryFlexibility Flexibility { get; set; } = ItineraryFlexibility.Flexible;
    public int? DurationMinutes { get; set; }
    public int SortOrder { get; set; }
    public string? ProviderPlaceId { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly StartsAt { get; set; }
    public DateOnly? EndsOn { get; set; }
    public TimeOnly? EndsAt { get; set; }
    public string? TimeZoneId { get; set; }
    public required string Title { get; set; }
    public required string City { get; set; }
    public string? TransferDestinationCity { get; set; }
    public string? CreationRequestHash { get; set; }
    public int? CreationRevision { get; set; }
    public required string LocationName { get; set; }
    public required string Address { get; set; }
    public required string ConfirmationCode { get; set; }
    public required string Notes { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string? Airline { get; set; }
    public string? FlightNumber { get; set; }
    public string? OriginName { get; set; }
    public string? DestinationName { get; set; }
    public string? OriginAirport { get; set; }
    public string? DestinationAirport { get; set; }
    public string? SourceName { get; set; }
    public string? SourceUrl { get; set; }
}
