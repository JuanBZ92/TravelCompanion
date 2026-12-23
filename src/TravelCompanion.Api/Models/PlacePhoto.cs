namespace TravelCompanion.Api.Models;

// The published place lives in the read-only Yuku catalog. Only its stable place_id is stored here.
public sealed class PlacePhoto
{
    public const int MaxBytes = 4 * 1024 * 1024;
    public required string PlaceId { get; init; }
    public Guid Version { get; set; } = Guid.NewGuid();
    public required byte[] Content { get; set; }
}
