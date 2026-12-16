namespace TravelCompanion.Api.Models;

public sealed class YukuCatalogVersion
{
    public Guid DestinationId { get; set; }
    public DateTimeOffset SourceUpdatedAtUtc { get; set; }
    public required string ContentHash { get; set; }
}

public sealed class YukuCatalogPlaceVersion
{
    public Guid DestinationId { get; set; }
    public required string PlaceId { get; set; }
    public bool IsRemoved { get; set; }
    public DateTimeOffset SourceUpdatedAtUtc { get; set; }
    public required string ContentHash { get; set; }
}
