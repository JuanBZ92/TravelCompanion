using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;

namespace TravelCompanion.Api.Services;

// The source only knows about Yuku. Destination IDs and traveler permissions belong to TravelCompanion.
public interface IPlaceSource
{
    Task<PlaceSelection> ReadAsync(CancellationToken cancellationToken);
}

public sealed record PlaceSelection(IReadOnlyList<YukuCatalogItem> Items, IReadOnlySet<string> ExcludedIds)
{
    public long Version { get; } = Fingerprint(Items);

    private static long Fingerprint(IReadOnlyList<YukuCatalogItem> items)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(items.OrderBy(item => item.GooglePlaceId, StringComparer.Ordinal));
        return BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(bytes)) & long.MaxValue;
    }

    public static Guid IdFor(string placeId)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("yuku:japan:place:" + placeId));
        bytes[6] = (byte)((bytes[6] & 15) | 0x80);
        bytes[8] = (byte)((bytes[8] & 63) | 0x80);
        return new Guid(bytes.AsSpan(0, 16), bigEndian: true);
    }
}

public sealed class PlaceSourceUnavailableException : Exception
{
    public PlaceSourceUnavailableException() : base("Place catalog unavailable.") { }
}

public sealed record PlaceCatalog(IReadOnlyList<Recommendation> Places, IReadOnlySet<string> ExcludedIds, long Version)
{
    public static readonly PlaceCatalog Empty = new([], new HashSet<string>(), 0);

    public static string? StablePlaceId(Recommendation? place) =>
        place is { IsCatalogArchived: false, ProviderPlaceId: { Length: > 0 and <= 160 } placeId }
            && PlaceSelection.IdFor(placeId) == place.Id ? placeId : null;

    public static async Task<PlaceCatalog> ReadAsync(TravelCompanionDbContext db, IPlaceSource? source, CancellationToken ct)
    {
        if (source is null)
        {
            if (db.Database.IsRelational()) throw new PlaceSourceUnavailableException();
            // Isolated in-memory fixtures only.
            var rows = await db.Recommendations.AsNoTracking().Include(r => r.Packages).ToListAsync(ct);
            var destinations = await db.Destinations.AsNoTracking().ToDictionaryAsync(d => d.Id, ct);
            foreach (var row in rows) row.Destination = destinations.GetValueOrDefault(row.DestinationId);
            return new(rows, new HashSet<string>(), 0);
        }

        var destination = await db.Destinations.AsNoTracking().SingleOrDefaultAsync(d => d.Slug == "japon", ct);
        if (destination is null) return Empty;
        var selection = await source.ReadAsync(ct);
        var places = new List<Recommendation>(selection.Items.Count);
        foreach (var item in selection.Items)
        {
            var row = new Recommendation
            {
                Id = PlaceSelection.IdFor(item.GooglePlaceId),
                DestinationId = destination.Id, Destination = destination,
                ExternalId = "google-" + item.GooglePlaceId,
                Title = "", Category = "", Neighborhood = "", Description = ""
            };
            YukuPlaceMapping.Apply(row, item);
            places.Add(row);
        }
        return new(places, selection.ExcludedIds, selection.Version);
    }
}
