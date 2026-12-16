using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using static TravelCompanion.Api.Services.YukuJapanRecommendationImportService;

namespace TravelCompanion.Api.Services;

public sealed record YukuCatalogBatch(DateTimeOffset SourceUpdatedAtUtc, YukuCatalogItem[] Items,
    string[] RemovedPlaceIds, bool InitialOnly = false, bool PerPlace = false);

public sealed record YukuCatalogItem(string GooglePlaceId, string Name, string City, string Kind,
    decimal Lat, decimal Lng, string[]? Tags = null, string? FoodType = null, string? FoodTypeEn = null,
    string? Note = null, string? NoteEn = null, string? ReservationLabel = null, string? ReservationLabelEn = null,
    string? PriceApprox = null, bool NeedsReservation = false, double? Rating = null, int? Confidence = null,
    string? Zone = null, bool Free = false);

public sealed record YukuCatalogResult(int Created, int Updated, int Archived, int Protected, bool Repeated,
    int Superseded = 0);
public sealed class YukuCatalogConflict(string message) : Exception(message);

public sealed class YukuCatalogSyncService(TravelCompanionDbContext db)
{
    public Task<YukuCatalogResult> SyncAsync(YukuCatalogBatch batch, DateTimeOffset now, CancellationToken ct)
    {
        Validate(batch, now);
        // PostgreSQL stores timestamps with microsecond precision.
        var instant = batch.SourceUpdatedAtUtc.ToUniversalTime().AddTicks(-(batch.SourceUpdatedAtUtc.Ticks % 10));

        return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            var items = batch.Items.OrderBy(item => item.GooglePlaceId, StringComparer.Ordinal).ToArray();
            var removed = batch.RemovedPlaceIds.Order(StringComparer.Ordinal).ToArray();
            await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
            if (db.Database.IsNpgsql())
                await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended('yuku:catalog:japon', 0))", ct);

            var destinationId = await db.Destinations.Where(d => d.Slug == "japon")
                .Select(d => (Guid?)d.Id).SingleOrDefaultAsync(ct)
                ?? throw new YukuCatalogConflict("Falta configurar el destino Japón.");
            var version = await db.YukuCatalogVersions.SingleOrDefaultAsync(v => v.DestinationId == destinationId, ct);
            if (!batch.PerPlace)
            {
                if (await db.YukuCatalogPlaceVersions.AnyAsync(v => v.DestinationId == destinationId, ct))
                    throw new YukuCatalogConflict("Este destino ya recibe cambios individuales de Supabase.");
                var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { items, removed })));
                if (version is not null)
                {
                    if (instant < version.SourceUpdatedAtUtc ||
                        (instant == version.SourceUpdatedAtUtc && version.ContentHash != hash))
                        throw new YukuCatalogConflict("Ya se procesó otra versión igual o posterior.");
                    if (instant == version.SourceUpdatedAtUtc)
                        return new YukuCatalogResult(0, 0, 0, 0, true);
                    if (batch.InitialOnly)
                        throw new YukuCatalogConflict("El catálogo ya se inicializó. Usá la fuente actualizada.");
                }
                else
                {
                    version = new YukuCatalogVersion { DestinationId = destinationId, ContentHash = hash };
                    db.YukuCatalogVersions.Add(version);
                }
                version.SourceUpdatedAtUtc = instant;
                version.ContentHash = hash;
            }

            var ids = items.Select(item => item.GooglePlaceId).Concat(removed).ToArray();
            var superseded = 0;
            if (batch.PerPlace)
            {
                // A later webhook for B must never suppress a delayed change to A. Keep a version
                // even for an unknown discarded place so a delayed creation cannot resurrect it.
                var revisions = await db.YukuCatalogPlaceVersions
                    .Where(v => v.DestinationId == destinationId && ids.Contains(v.PlaceId))
                    .ToDictionaryAsync(v => v.PlaceId, StringComparer.Ordinal, ct);
                bool Accept(string id, YukuCatalogItem? item)
                {
                    var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(item)));
                    if (revisions.TryGetValue(id, out var saved))
                    {
                        if (instant < saved.SourceUpdatedAtUtc) { superseded++; return false; }
                        if (instant == saved.SourceUpdatedAtUtc)
                        {
                            if (saved.ContentHash != fingerprint)
                                throw new YukuCatalogConflict("Dos cambios distintos de una ficha tienen la misma versión.");
                            return false;
                        }
                        saved.SourceUpdatedAtUtc = instant;
                        saved.ContentHash = fingerprint;
                        saved.IsRemoved = item is null;
                    }
                    else
                    {
                        if (version is not null && instant <= version.SourceUpdatedAtUtc)
                        {
                            superseded++;
                            return false;
                        }
                        db.YukuCatalogPlaceVersions.Add(new YukuCatalogPlaceVersion
                        {
                            DestinationId = destinationId, PlaceId = id, IsRemoved = item is null,
                            SourceUpdatedAtUtc = instant, ContentHash = fingerprint
                        });
                    }
                    return true;
                }
                items = items.Where(i => Accept(i.GooglePlaceId, i)).ToArray();
                removed = removed.Where(id => Accept(id, null)).ToArray();
                if (items.Length + removed.Length == 0)
                    return new YukuCatalogResult(0, 0, 0, 0, superseded == 0, superseded);
            }

            // Resolve archived rows by the same identity so reactivation preserves favorites and schedules.
            var aliases = items.SelectMany(i => new[] { CreateExternalId(i.City, i.Name), $"google-{i.GooglePlaceId}" })
                .Distinct().ToArray();
            var candidates = await db.Recommendations.IgnoreQueryFilters()
                .Where(r => r.DestinationId == destinationId &&
                    (ids.Contains(r.ProviderPlaceId!) || aliases.Contains(r.ExternalId!)))
                .ToListAsync(ct);
            var existing = candidates.Where(r => r.ProviderPlaceId != null)
                .ToDictionary(r => r.ProviderPlaceId!, StringComparer.Ordinal);
            var legacy = candidates.Where(r => r.ExternalId != null)
                .ToDictionary(r => r.ExternalId!, StringComparer.Ordinal);
            var created = 0;
            var archived = 0;
            var protectedCount = 0;
            foreach (var item in items)
            {
                var googleKey = $"google-{item.GooglePlaceId}";
                var row = existing.GetValueOrDefault(item.GooglePlaceId)
                    ?? legacy.GetValueOrDefault(googleKey)
                    ?? legacy.GetValueOrDefault(CreateExternalId(item.City, item.Name));
                if (row is null)
                {
                    row = new Recommendation
                    {
                        Id = Guid.NewGuid(), DestinationId = destinationId, ExternalId = googleKey,
                        Title = "", Category = "", Neighborhood = "", Description = ""
                    };
                    db.Recommendations.Add(row);
                    created++;
                }
                else if (!CanManage(row) || (row.ProviderPlaceId != null && row.ProviderPlaceId != item.GooglePlaceId)
                    || (row.ProviderPlaceId == null && FreeMapPreviewService.CalculateDistanceKm(
                        row.Latitude, row.Longitude, item.Lat, item.Lng) > 0.1m))
                {
                    protectedCount++;
                    continue;
                }
                Apply(row, item);
            }

            // Missing entries are never deletions. Only an explicit withdrawal can retire a place.
            foreach (var id in removed)
            {
                if (!existing.TryGetValue(id, out var row) || row.IsCatalogArchived) continue;
                if (!CanManage(row)) { protectedCount++; continue; }
                row.ManagedByYukuCatalog = true;
                row.IsCatalogArchived = true;
                row.IsFreePreview = false;
                archived++;
            }

            var updated = db.ChangeTracker.Entries<Recommendation>()
                .Count(e => e.State == EntityState.Modified && !e.Entity.IsCatalogArchived);
            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
            return new YukuCatalogResult(created, updated, archived, protectedCount, false, superseded);
        });
    }

    private static bool CanManage(Recommendation row) =>
        row.ManagedByYukuCatalog || row.SourceName is SourceName or BilingualSourceName;

    private static void Apply(Recommendation row, YukuCatalogItem item)
    {
        var type = item.FoodType ?? item.Kind;
        row.ManagedByYukuCatalog = true;
        row.IsCatalogArchived = false;
        row.IsFreePreview = item.Free;
        row.ProviderPlaceId = item.GooglePlaceId;
        row.Title = item.Name.Trim();
        row.Category = item.Kind switch
        {
            "hotel" => "Hotel",
            "market" or "shop" => "Shopping",
            "bar" => "Nightlife",
            "place" => InferCategory(type) is "Nature" ? "Nature" : "Culture",
            _ => "Food"
        };
        row.CitySlug = RecommendationCitySlug.FromCity(item.City);
        row.Neighborhood = string.IsNullOrWhiteSpace(item.Zone) ? $"{item.City}, Japan" : $"{item.City}, {item.Zone}, Japan";
        row.Latitude = decimal.Round(item.Lat, 6);
        row.Longitude = decimal.Round(item.Lng, 6);
        row.Description = string.IsNullOrWhiteSpace(item.Note) ? type : item.Note;
        row.DescriptionEn = item.NoteEn;
        row.ExtraDescription = row.ExtraDescriptionEn = null;
        row.RefinedType = item.FoodType;
        row.RefinedTypeEn = item.FoodTypeEn;
        row.ReservationInstructions = item.ReservationLabel;
        row.ReservationInstructionsEn = item.ReservationLabelEn;
        row.OriginalPrice = item.PriceApprox;
        row.IsPriceKnown = !string.IsNullOrWhiteSpace(item.PriceApprox);
        row.PriceLevel = InferPriceLevel(item.PriceApprox ?? "", []);
        row.SuggestedDurationMinutes = InferDurationMinutes(type);
        row.Rating = item.Rating;
        row.VerificationConfidence = item.Confidence;
        row.SourceName = "YUKU Japan Curador";
        row.SourceUrl = $"https://www.google.com/maps/search/?api=1&query={row.ProviderPlaceId}&query_place_id={row.ProviderPlaceId}";
        var tags = (item.Tags ?? []).Append(item.Kind)
            .Concat(item.NeedsReservation ? ["reserva"] : Array.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (!row.Tags.SequenceEqual(tags)) row.Tags = tags;
        // ExternalId, access, packages and local annotations stay under TravelCompanion control.
    }

    private static void Validate(YukuCatalogBatch batch, DateTimeOffset now)
    {
        if (batch.SourceUpdatedAtUtc < DateTimeOffset.UnixEpoch || batch.SourceUpdatedAtUtc > now.AddMinutes(5) ||
            batch.Items is null || batch.RemovedPlaceIds is null ||
            batch.Items.Length + batch.RemovedPlaceIds.Length is 0 or > 5000 ||
            (batch.InitialOnly && (batch.PerPlace || batch.RemovedPlaceIds.Length != 0)))
            throw new ValidationException("Revisá la versión y el tamaño del catálogo.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        bool Unique(string id) => id is { Length: >= 8 and <= 128 } && id.StartsWith("ChIJ", StringComparison.Ordinal)
            && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') && ids.Add(id);
        static bool Text(string? s, int max) => s is null || (s.Length <= max && !s.Contains('\0'));
        foreach (var i in batch.Items)
        {
            if (i is null || !Unique(i.GooglePlaceId) || string.IsNullOrWhiteSpace(i.Name) || !Text(i.Name, 160)
                || !Text(i.City, 80) || string.IsNullOrWhiteSpace(RecommendationCitySlug.FromCity(i.City))
                || !Text(i.Zone, 30) || i.Lat is < 20 or > 46 || i.Lng is < 122 or > 154
                || i.Kind is not ("restaurant" or "cafe" or "place" or "hotel" or "bar" or "market" or "shop" or "other")
                || i.Rating is < 0 or > 5 || i.Confidence is < 1 or > 5
                || !Text(i.Note, 4000) || !Text(i.NoteEn, 4000) || !Text(i.PriceApprox, 256)
                || !Text(i.FoodType, 160) || !Text(i.FoodTypeEn, 160)
                || !Text(i.ReservationLabel, 2000) || !Text(i.ReservationLabelEn, 2000)
                || i.Tags is { Length: > 32 } || i.Tags?.Any(t => string.IsNullOrWhiteSpace(t) || !Text(t, 160)) == true)
                throw new ValidationException("Hay una ficha inválida o un identificador repetido.");
        }
        if (batch.RemovedPlaceIds.Any(id => !Unique(id)))
            throw new ValidationException("Hay una baja inválida, repetida o también presente como alta.");
    }
}
