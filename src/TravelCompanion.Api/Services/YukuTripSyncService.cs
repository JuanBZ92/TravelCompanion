using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

public sealed record YukuPreview(YukuExport Export, Guid? TripId, Guid? PreviousPublication, int Revision,
    bool Changed, int Added, int Removed, int Retained, IReadOnlyList<string> Changes);
public sealed record YukuPublished(Guid TripId, int Revision, bool Changed);
public sealed record YukuPublicationTarget(Guid? TripId, int ExpectedRevision);

public sealed class YukuTripSyncService(TravelCompanionDbContext db, IPasswordHasher<Trip> pinHasher)
{
    internal const string PublicationKind = "YukuPublished";
    private const string Source = "Yuku JSON";
    private const string Zone = "Asia/Tokyo";

    public async Task<YukuPreview> PreviewAsync(byte[] json, bool includeCodes, CancellationToken ct)
    {
        var export = YukuTripJson.Parse(json, includeCodes);
        var state = await LoadAsync(export, false, ct);
        return state.Preview;
    }

    public Task<YukuPublished> PublishAsync(YukuPreview preview, string? newPin, CancellationToken ct) =>
        CommitAsync(preview.Export, newPin, preview, null, ct);

    public Task<YukuPublished> PublishFromServerAsync(YukuExport export, YukuPublicationTarget target,
        string? newPin, CancellationToken ct) =>
        CommitAsync(export, newPin, null, target, ct);

    private Task<YukuPublished> CommitAsync(YukuExport export, string? newPin, YukuPreview? preview,
        YukuPublicationTarget? target, CancellationToken ct) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
            // Serialize initial linkage and PIN checks even when there is no trip row to lock yet.
            if (db.Database.IsNpgsql())
                await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended('yuku:publish', 0))", ct);

            var state = await LoadAsync(export, true, ct);
            if (target is not null)
                ValidateTarget(state, target, newPin);
            if (state.Previous?.SourceUpdatedAtUtc == export.UpdatedAtUtc)
                return new YukuPublished(state.Previous.TripId, state.Preview.Revision, false);

            if (preview is not null && (preview.TripId != state.Preview.TripId || preview.Revision != state.Preview.Revision ||
                preview.PreviousPublication != state.Preview.PreviousPublication || preview.Changed != state.Preview.Changed ||
                !preview.Changes.SequenceEqual(state.Preview.Changes)))
                throw new ValidationException("El viaje cambió desde la vista previa. Volvé a revisar el archivo.");

            var now = DateTimeOffset.UtcNow;
            var trip = state.Trip ?? await CreateTripAsync(export, state.DestinationId, newPin, now, ct);
            if (state.Preview.Changed)
            {
                await ApplyPlanAsync(trip, export.Plan, state.Matches, ct);
                trip.PlanRevision++;
                trip.UpdatedAtUtc = now;
                trip.PublishedAtUtc = now;
                db.TripSynchronizationWorks.Add(new TripSynchronizationWork
                {
                    Id = Guid.NewGuid(), TripId = trip.Id, AppUserId = trip.AppUserId!.Value,
                    Kind = PublicationKind, Revision = trip.PlanRevision, CreatedAtUtc = now, NextAttemptAtUtc = now
                });
            }

            // Advance the source watermark even for a change that only affected private fields.
            db.YukuTripPublications.Add(new YukuTripPublication
            {
                Id = Guid.NewGuid(), TripId = trip.Id, AppUserId = trip.AppUserId!.Value,
                SourceKey = export.SourceKey, SourceUpdatedAtUtc = export.UpdatedAtUtc,
                ContentHash = state.Hash, SnapshotJson = state.Json,
                PlanRevision = trip.PlanRevision, PublishedAtUtc = now
            });
            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
            return new YukuPublished(trip.Id, trip.PlanRevision, state.Preview.Changed);
        });

    // Check the binding under the same lock as the write, including on an exact retry.
    private void ValidateTarget(State state, YukuPublicationTarget target, string? newPin)
    {
        var retry = state.Previous?.SourceUpdatedAtUtc == state.Preview.Export.UpdatedAtUtc;
        if (target.TripId is null)
        {
            if (target.ExpectedRevision != 0 || newPin is not { Length: 6 } || !newPin.All(char.IsAsciiDigit))
                throw new ValidationException("El alta necesita un PIN nuevo y revisión cero.");
            if (state.Trip is not null && (!retry || state.Trip.PlanRevision != 1 ||
                state.Trip.AccessPinHash is not { } hash ||
                pinHasher.VerifyHashedPassword(state.Trip, hash, newPin) == PasswordVerificationResult.Failed))
                throw new ValidationException("El identificador de Yuku ya está vinculado.");
            return;
        }

        if (state.Trip is not { } trip || trip.Id != target.TripId || newPin is not null || target.ExpectedRevision < 1)
            throw new ValidationException("El vínculo no coincide con el viaje publicado.");
        var retryOfLastChange = retry && trip.PlanRevision == state.Previous!.PlanRevision &&
            trip.PlanRevision - 1 == target.ExpectedRevision;
        if (trip.PlanRevision != target.ExpectedRevision && !retryOfLastChange)
            throw new ValidationException("El vínculo o la revisión no coinciden con el viaje publicado.");
        if (!retry && trip.Reservations.Any(r => r.SourceName == Source && r.ConfirmationCode.Length > 0))
            throw new ValidationException("El viaje tiene códigos compartidos. Revisalo desde administración.");
    }

    private sealed record State(YukuPreview Preview, Guid DestinationId, YukuTripPublication? Previous,
        Trip? Trip, string Hash, string Json, Matches Matches);

    private async Task<State> LoadAsync(YukuExport export, bool publish, CancellationToken ct)
    {
        var destinationId = await db.Destinations.Where(d => d.Slug == "japon")
            .Select(d => d.Id).SingleOrDefaultAsync(ct);
        if (destinationId == Guid.Empty) throw new ValidationException("Primero configurá el destino Japón (japon).");
        var previous = await db.YukuTripPublications.AsNoTracking().Where(p => p.SourceKey == export.SourceKey)
            .OrderByDescending(p => p.SourceUpdatedAtUtc).FirstOrDefaultAsync(ct);
        var json = JsonSerializer.Serialize(export.Plan);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        var externalId = "yuku:" + export.SourceKey;
        Trip? trip = null;
        if (previous is null)
        {
            if (await db.Trips.AnyAsync(t => t.ExternalId == externalId, ct))
                throw new ValidationException("Este identificador ya pertenece a un viaje sin vínculo verificable.");
        }
        else
        {
            if (export.UpdatedAtUtc < previous.SourceUpdatedAtUtc)
                throw new ValidationException("Ya se publicó una versión más reciente de este viaje.");
            if (export.UpdatedAtUtc == previous.SourceUpdatedAtUtc && hash != previous.ContentHash)
                throw new ValidationException("La misma versión tiene contenido distinto. Generá una nueva exportación.");
            if (publish) await TripConcurrencyLock.LockAsync(db, previous.TripId, ct);
            var query = publish ? db.Trips.AsTracking() : db.Trips.AsNoTracking();
            trip = await query.Include(t => t.AppUser).Include(t => t.Reservations).ThenInclude(r => r.TripDayBlock)
                .Include(t => t.DayPlans).ThenInclude(d => d.Blocks).AsSplitQuery()
                .SingleOrDefaultAsync(t => t.Id == previous.TripId, ct);
            if (trip is null || trip.ExternalId != externalId || trip.AppUserId != previous.AppUserId ||
                trip.AppUser is not { DeletedAtUtc: null } || trip.DestinationId != destinationId ||
                trip.IsArchived || trip.ExperienceMode != ExperienceMode.CuratedPremium ||
                trip.PublicationStatus != TripPublicationStatus.Published ||
                await db.TripPlanDrafts.AnyAsync(d => d.TripId == previous.TripId, ct))
                throw new ValidationException("El destino debe ser el viaje Premium original, activo y sin borradores locales.");
        }

        var matches = Match(export.Plan, trip?.Reservations ?? []);
        var changed = previous?.ContentHash != hash;
        var preview = new YukuPreview(export, trip?.Id, previous?.Id, trip?.PlanRevision ?? 0,
            changed, matches.NewCount, matches.Remove.Length, matches.Existing.Count,
            changed && previous is not null ? DescribeChanges(export.Plan, matches).ToArray() : []);
        return new(preview, destinationId, previous, trip, hash, json, matches);
    }

    private async Task<Trip> CreateTripAsync(YukuExport export, Guid destinationId, string? pin,
        DateTimeOffset now, CancellationToken ct)
    {
        if (pin is not { Length: 6 } || !pin.All(char.IsAsciiDigit) ||
            !await AccessPinAvailability.IsAvailableAsync(db, pin, cancellationToken: ct))
            throw new ValidationException("Elegí un PIN de seis números que esté disponible.");
        var id = Guid.NewGuid();
        var user = new AppUser
        {
            Id = Guid.NewGuid(), Email = $"trip-{id:N}@travelcompanion.local",
            DisplayName = export.Plan.Title, PasswordHash = "", MustChangePassword = false
        };
        var trip = new Trip
        {
            Id = id, ExternalId = "yuku:" + export.SourceKey, AppUser = user, AppUserId = user.Id,
            DestinationId = destinationId, TravelerName = export.Plan.Title, TimeZoneId = Zone,
            AccessPinUpdatedAt = now, ExperienceMode = ExperienceMode.CuratedPremium,
            PublicationStatus = TripPublicationStatus.Published
        };
        trip.AccessPinHash = pinHasher.HashPassword(trip, pin);
        db.Trips.Add(trip);
        return trip;
    }

    private sealed record Matches(Dictionary<string, Reservation> Existing, Reservation[] Remove, int NewCount);

    private static IEnumerable<string> DescribeChanges(YukuPlan plan, Matches matches)
    {
        foreach (var removed in matches.Remove.OrderBy(r => r.Date).ThenBy(r => r.Id))
            yield return $"Se retira {removed.Title} del {removed.Date:dd/MM}.";
        foreach (var day in plan.Days)
        {
            foreach (var visit in day.Visits)
            {
                if (!matches.Existing.TryGetValue(visit.Key, out var item))
                {
                    yield return $"Se agrega {visit.Name} el {day.Date:dd/MM}.";
                    continue;
                }
                var previous = item.PlanningKind != ScheduleItemKind.ConfirmedReservation ? "sin reserva" :
                    item.TimePrecision == ItineraryTimePrecision.Exact ? item.StartsAt.ToString("HH:mm") : item.Notes.Split(" · ")[0];
                var next = !visit.Booked ? "sin reserva" : visit.Times.Length == 1 ? visit.Windows : "Turnos: " + visit.Windows;
                if (day.Date != item.Date || previous != next || item.TripDayBlock?.PeriodKey != visit.Period)
                    yield return $"{visit.Name} · {item.Date:dd/MM} {previous} → {day.Date:dd/MM} {next}";
            }
        }
        foreach (var (key, start, _) in Stays(plan))
        {
            if (!matches.Existing.TryGetValue(key, out var item))
                yield return $"Se agrega el alojamiento {start.Hotel} el {start.Date:dd/MM}.";
            else if (item.Title != start.Hotel || item.Date != start.Date)
                yield return $"Alojamiento · {item.Date:dd/MM} {item.Title} → {start.Date:dd/MM} {start.Hotel}";
        }
    }

    private static Matches Match(YukuPlan plan, List<Reservation> reservations)
    {
        var keys = plan.Days.SelectMany(d => d.Visits.Select(v => v.Key))
            .Concat(Stays(plan).Select(s => s.Key)).ToHashSet(StringComparer.Ordinal);
        var existing = new Dictionary<string, Reservation>();
        var missing = new List<Reservation>();
        foreach (var item in reservations)
        {
            if (item.Owner != ItineraryItemOwner.Yuku || item.SourceName != Source ||
                item.ItemSource != ItineraryItemSource.YukuRecommendation || item.ExternalId is null)
            {
                if (item.ExternalId is not null && keys.Contains(item.ExternalId))
                    throw new ValidationException("Una actividad local ya ocupa la identidad importada.");
                continue;
            }
            if (keys.Contains(item.ExternalId)) existing.Add(item.ExternalId, item);
            else missing.Add(item);
        }

        // Match exact occurrences first. Only move a repeated place when the remaining pair is unambiguous.
        foreach (var group in keys.Except(existing.Keys).Where(k => k.StartsWith("place:", StringComparison.Ordinal))
                     .GroupBy(k => k[..k.LastIndexOf(':')]))
        {
            var candidates = missing.Where(r => r.ExternalId!.StartsWith(group.Key + ":", StringComparison.Ordinal)).ToArray();
            if (candidates.Length == 0) continue;
            if (candidates.Length != 1 || group.Count() != 1)
                throw new ValidationException("Hay visitas repetidas que cambiaron de franja. Se necesita un ID de visita para distinguirlas.");
            existing.Add(group.Single(), candidates[0]);
            missing.Remove(candidates[0]);
        }
        return new(existing, missing.ToArray(), keys.Count - existing.Count);
    }

    private static IEnumerable<(string Key, YukuDay Start, YukuDay Last)> Stays(YukuPlan plan)
    {
        for (var i = 0; i < plan.Days.Length; i++)
        {
            var start = plan.Days[i];
            // A departure-day base is useful for Today but does not imply another night.
            if (start.Departure || start.Hotel.Length == 0) continue;
            while (i + 1 < plan.Days.Length && !plan.Days[i + 1].Departure &&
                   plan.Days[i + 1].Hotel == start.Hotel && plan.Days[i + 1].City == start.City)
                i++;
            yield return ($"hotel:{start.Number}", start, plan.Days[i]);
        }
    }

    private async Task ApplyPlanAsync(Trip trip, YukuPlan plan, Matches matches, CancellationToken ct)
    {
        var placeIds = plan.Days.SelectMany(d => d.Visits).Select(v => v.PlaceId).OfType<string>().Distinct().ToArray();
        var catalog = await db.Recommendations.AsNoTracking()
            .Where(r => r.DestinationId == trip.DestinationId && r.ProviderPlaceId != null && placeIds.Contains(r.ProviderPlaceId))
            .Select(r => new { r.ProviderPlaceId, r.Id }).ToListAsync(ct);
        var links = catalog.GroupBy(r => r.ProviderPlaceId!).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => (Guid?)g.Single().Id);

        trip.TravelerName = plan.Title;
        trip.StartsOn = plan.Days[0].Date;
        trip.EndsOn = plan.Days[^1].Date;
        trip.TimeZoneId = Zone;
        db.Reservations.RemoveRange(matches.Remove);
        var days = trip.DayPlans.ToDictionary(d => d.DayNumber);
        var obsolete = days.Values.Where(d => d.DayNumber > plan.Days.Length).ToArray();
        if (obsolete.SelectMany(d => d.Blocks).Any(b => trip.Reservations.Any(r =>
            r.TripDayBlockId == b.Id && !matches.Existing.ContainsValue(r) && !matches.Remove.Contains(r))))
            throw new ValidationException("Un día eliminado tiene actividades locales. Revisá el viaje antes de publicar.");
        db.TripDayPlans.RemoveRange(obsolete);
        foreach (var day in plan.Days)
        {
            if (!days.TryGetValue(day.Number, out var entity))
            {
                entity = new TripDayPlan { Id = Guid.NewGuid(), TripId = trip.Id, DayNumber = day.Number };
                db.TripDayPlans.Add(entity);
            }
            entity.Date = day.Date;
            entity.City = day.City;
            entity.Introduction = day.Introduction;
            entity.HotelBase = day.Hotel;
            entity.BaseLatitude = day.Latitude;
            entity.BaseLongitude = day.Longitude;
            foreach (var period in TripPlanPeriods.All)
            {
                var block = entity.Blocks.SingleOrDefault(b => b.PeriodKey == period.Key);
                if (block is null)
                {
                    block = new TripDayBlock { Id = Guid.NewGuid(), TripDayPlanId = entity.Id, PeriodKey = period.Key };
                    db.TripDayBlocks.Add(block);
                }
                block.SortOrder = period.SortOrder;
                block.AutofillEnabled = false;
                var order = 0;
                foreach (var visit in day.Visits.Where(v => v.Period == period.Key))
                {
                    var item = Upsert(visit.Key, day, visit.Name, visit.Latitude, visit.Longitude);
                    item.TripDayBlockId = block.Id;
                    item.SortOrder = ++order;
                    item.PlanningKind = visit.Booked ? ScheduleItemKind.ConfirmedReservation : ScheduleItemKind.Recommendation;
                    item.Flexibility = visit.Booked ? ItineraryFlexibility.ConfirmedReservation : ItineraryFlexibility.Flexible;
                    item.TimePrecision = visit.Times.Length == 1 ? ItineraryTimePrecision.Exact : ItineraryTimePrecision.PeriodOnly;
                    item.StartsAt = visit.Times.Length == 1 ? visit.Times[0] : period.StartsAt;
                    item.ReminderEnabled = visit.Times.Length == 1 ? null : false;
                    item.Notes = string.Join(" · ", new[] { visit.Times.Length > 1 ? "Turnos: " + visit.Windows : null,
                        visit.Pax.HasValue ? $"{visit.Pax} personas" : null }.OfType<string>());
                    item.ConfirmationCode = visit.Code;
                    item.ProviderPlaceId = visit.PlaceId;
                    item.RecommendationId = visit.PlaceId is null ? null : links.GetValueOrDefault(visit.PlaceId);
                    item.SourceUrl = visit.MapsUrl;
                }
            }
        }

        foreach (var (key, start, last) in Stays(plan))
        {
            var item = Upsert(key, start, start.Hotel, start.Latitude, start.Longitude);
            item.Type = ReservationType.Lodging;
            item.PlanningKind = ScheduleItemKind.ConfirmedReservation;
            item.StartsAt = start.CheckIn ?? new TimeOnly(15, 0);
            item.TimePrecision = start.CheckIn.HasValue ? ItineraryTimePrecision.Exact : ItineraryTimePrecision.PeriodOnly;
            item.EndsOn = last.Date.AddDays(1);
            item.EndsAt = last.CheckOut;
        }

        Reservation Upsert(string key, YukuDay day, string name, decimal? lat, decimal? lng)
        {
            if (!matches.Existing.TryGetValue(key, out var item))
            {
                item = new Reservation
                {
                    Id = Guid.NewGuid(), TripId = trip.Id, SourceName = Source, Owner = ItineraryItemOwner.Yuku,
                    ItemSource = ItineraryItemSource.YukuRecommendation, Title = name, LocationName = name,
                    City = day.City, Address = "", Notes = "", ConfirmationCode = ""
                };
                db.Reservations.Add(item);
            }
            item.ExternalId = key;
            item.Date = day.Date;
            item.City = day.City;
            item.Title = item.LocationName = name;
            item.Latitude = lat;
            item.Longitude = lng;
            item.TimeZoneId = Zone;
            return item;
        }
    }
}
