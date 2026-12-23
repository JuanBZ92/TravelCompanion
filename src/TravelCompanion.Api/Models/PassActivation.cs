namespace TravelCompanion.Api.Models;

// No bearer or PIN is persisted. Deleting the trip removes this receipt, never
// the grant's RedeemedAtUtc marker, which prevents a second owner claiming it.
public sealed class PassActivation
{
    public Guid SourceSessionId { get; set; }
    public AppUserSession SourceSession { get; set; } = null!;
    public Guid ActivationId { get; set; }
    public Guid PaidSessionId { get; set; }
    public AppUserSession PaidSession { get; set; } = null!;
    public Guid GrantId { get; set; }
    public BuilderAccessGrant Grant { get; set; } = null!;
    public Guid? TripId { get; set; }
}
