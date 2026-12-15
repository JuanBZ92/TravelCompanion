namespace TravelCompanion.Api.Models;

// Only the normalized traveler-facing content is retained, never the operator export.
public sealed class YukuTripPublication
{
    public Guid Id { get; set; }
    public Guid TripId { get; set; }
    public Guid AppUserId { get; set; }
    public required string SourceKey { get; set; }
    public DateTimeOffset SourceUpdatedAtUtc { get; set; }
    public required string ContentHash { get; set; }
    public required string SnapshotJson { get; set; }
    public int PlanRevision { get; set; }
    public DateTimeOffset PublishedAtUtc { get; set; }
}
