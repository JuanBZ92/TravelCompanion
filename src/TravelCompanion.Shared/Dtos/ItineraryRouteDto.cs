namespace TravelCompanion.Shared.Dtos;

public sealed record ItineraryRouteRequest(string Mode, decimal? Latitude = null, decimal? Longitude = null)
{
    // Optional additions preserve the existing hotel/GPS request shape.
    public string? OriginKind { get; init; }
    public Guid? PreviousActivityId { get; init; }
    public int ArrivalMarginMinutes { get; init; } = 10;
    public bool IncludeGeometry { get; init; }
    public Guid? ExpectedTripId { get; init; }
    public int? ExpectedRevision { get; init; }
}

public sealed record ItineraryRoutePointDto(double Latitude, double Longitude);

public sealed record ItineraryRouteDto(string Mode, string Status, string Origin, int? Minutes = null,
    DateTimeOffset? LeaveAt = null, bool DeparturePassed = false, string? DepartureLabel = null,
    string? OriginKind = null)
{
    public int ArrivalMarginMinutes { get; init; } = 10;
    public bool PreviousActivityOverlapsDeparture { get; init; }
    public IReadOnlyList<ItineraryRoutePointDto>? Geometry { get; init; }
}
