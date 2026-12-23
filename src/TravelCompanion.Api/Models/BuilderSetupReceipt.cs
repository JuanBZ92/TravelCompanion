namespace TravelCompanion.Api.Models;

// Scope the retry to the authenticated session. Clearing TripId on deletion
// keeps a late retry from recreating a deliberately removed itinerary.
public sealed class BuilderSetupReceipt
{
    public Guid OperationId { get; set; }
    public Guid SessionId { get; set; }
    public Guid? TripId { get; set; }
    public int Revision { get; set; }
    public required string RequestHash { get; set; }
}
