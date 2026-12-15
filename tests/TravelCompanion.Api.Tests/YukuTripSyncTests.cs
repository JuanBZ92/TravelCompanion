using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed class YukuTripSyncTests
{
    internal static async Task SeedAsync(TravelCompanionDbContext db)
    {
        db.Destinations.Add(new Destination
        {
            Id = Guid.NewGuid(), Name = "Japón", Country = "Japón", Slug = "japon",
            HeroImageUrl = "", ShortDescription = "", TimeZoneId = "Asia/Tokyo"
        });
        await db.SaveChangesAsync();
    }

    private static TravelCompanionDbContext Open() => new(new DbContextOptionsBuilder<TravelCompanionDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static YukuTripSyncService Service(TravelCompanionDbContext db) => new(db, new PasswordHasher<Trip>());

    internal static byte[] Sample(int version = 1, string time = "20:00", string slug = "grupo-prueba",
        Action<JsonNode>? edit = null)
    {
        var days = new[] { 1, 2 }.Select(day => new
        {
            id = $"day-{day}", dayNumber = day, date = $"2026-11-0{day}", city = "Tokio",
            hotel = "Hotel A", hotelLat = 35.1, hotelLng = 139.5, hotelCheckIn = "15:00", hotelCheckOut = "11:00",
            altHotels = new[] { new { group = "PRIVATE", name = "PRIVATE" } },
            moments = new[] { "morning", "midday", "afternoon", "evening" }.Select(key => new
            {
                key, storyNote = "PRIVATE",
                places = new
                {
                    selections = key == "morning" ? new[] { new { id = "garden", reservation = new { mode = "none" } } } : [],
                    selectedSnapshot = key == "morning" ? new[] { new { id = "garden", name = "Jardín" } } : []
                },
                food = new
                {
                    selections = day == 1 && key == "evening" ? new[]
                    {
                        new { id = "sushi", reservation = new { mode = "booked", confirmed = true, time, pax = 6, code = "CODE", note = "PRIVATE" } }
                    } : [],
                    selectedSnapshot = day == 1 && key == "evening" ? new[]
                    {
                        new { id = "sushi", name = "Cena", lat = 35.11, lng = 139.45, note = "PRIVATE",
                            googlePlaceId = "google-id", mapsUrl = "https://maps.app.goo.gl/example" }
                    } : []
                }
            })
        });
        var node = JsonSerializer.SerializeToNode(new
        {
            slug, title = "Japón de prueba", updatedAt = $"2026-11-01T12:00:{version:00}.000Z", pin = "PRIVATE",
            preTrip = new { days = new[] { new { dayId = "day-1", confirmed = true, body = "Introducción" },
                new { dayId = "day-2", confirmed = false, body = "PRIVATE" } } },
            days, pendings = new[] { "PRIVATE" }
        })!;
        edit?.Invoke(node);
        return JsonSerializer.SerializeToUtf8Bytes(node);
    }

    private static JsonNode Slot(JsonNode trip, int day, int period, string category = "food") =>
        trip["days"]![day]!["moments"]![period]![category]!;

    [Fact]
    public void Parser_filters_private_data_and_preserves_every_turn()
    {
        var json = Sample(time: "12:45 / 13:00 / 13:45");
        var export = YukuTripJson.Parse(json);
        Assert.DoesNotContain("PRIVATE", JsonSerializer.Serialize(export));
        Assert.DoesNotContain("CODE", JsonSerializer.Serialize(export));
        Assert.Equal("CODE", YukuTripJson.Parse(json, true).Plan.Days[0].Visits[1].Code);
        Assert.True(export.HasAlternativeHotels);
        Assert.Equal("Introducción", export.Plan.Days[0].Introduction);
        Assert.Equal("", export.Plan.Days[1].Introduction);
        var visit = Assert.Single(export.Plan.Days.SelectMany(d => d.Visits), v => v.Booked);
        Assert.Equal("12:45 / 13:00 / 13:45", visit.Windows);
        Assert.Equal("night", visit.Period);
        Assert.Equal(6, visit.Pax);
        Assert.Equal("google-id", visit.PlaceId);
    }

    [Fact]
    public void Parser_rejects_malformed_partial_and_ambiguous_exports()
    {
        foreach (var json in new[]
        {
            new byte[YukuTripJson.MaxBytes + 1], Encoding.UTF8.GetBytes("{"), Sample(time: "28:72"),
            Sample(edit: t => t["days"]![0]!["moments"]![0] = null),
            Sample(edit: t => t["days"]![1]!["date"] = "2026-11-01"),
            Sample(edit: t => Slot(t, 0, 3)["selectedSnapshot"] = new JsonArray()),
            Sample(edit: t => Slot(t, 0, 3)["selectedSnapshot"]![0]!["mapsUrl"] = "https://www.google.com.example.org/maps"),
            Sample(edit: t => Slot(t, 0, 3)["selections"]!.AsArray().Add(Slot(t, 0, 3)["selections"]![0]!.DeepClone())),
            Sample(edit: t => t["days"]![0]!["fixed"] = new JsonArray("unknown"))
        })
            Assert.Throws<ValidationException>(() => YukuTripJson.Parse(json));
    }

    [Fact]
    public async Task Reimport_preserves_identity_manual_items_and_personal_data_across_moves_and_removals()
    {
        await using var db = Open();
        await SeedAsync(db);
        var catalogId = Guid.NewGuid();
        db.Recommendations.Add(new Recommendation
        {
            Id = catalogId, DestinationId = (await db.Destinations.SingleAsync()).Id, ProviderPlaceId = "google-id",
            Title = "Restaurante de catálogo", Category = "food", Neighborhood = "", Description = ""
        });
        await db.SaveChangesAsync();
        var service = Service(db);
        var first = await service.PreviewAsync(Sample(), false, default);
        Assert.Empty(db.Trips);
        Assert.Empty(db.YukuTripPublications);
        Assert.Equal(4, first.Added);
        var result = await service.PublishAsync(first, "195672", default);
        var trip = await db.Trips.SingleAsync();
        var dinner = await db.Reservations.SingleAsync(r => r.Title == "Cena");
        Assert.Equal(catalogId, dinner.RecommendationId);
        var gardenIds = await db.Reservations.Where(r => r.Title == "Jardín").OrderBy(r => r.Date).Select(r => r.Id).ToArrayAsync();
        Assert.Equal(2, gardenIds.Distinct().Count());
        Assert.Equal(ExperienceMode.CuratedPremium, trip.ExperienceMode);
        Assert.False(TravelerAccessService.CreateCapabilities(trip.ExperienceMode, false).CanEditItinerary);
        Assert.Equal(8, await db.TripDayBlocks.CountAsync(b => !b.AutofillEnabled));
        var user = trip.AppUserId!.Value;
        db.TravelDocuments.Add(new TravelDocument { Id = Guid.NewGuid(), TripId = trip.Id, Title = "Documento" });
        db.RecommendationInteractionSignals.Add(new RecommendationInteractionSignal
        {
            Id = Guid.NewGuid(), TripId = trip.Id, UserId = user, RecommendationId = catalogId, Signal = RecommendationSignal.Saved
        });
        db.JournalNotes.Add(new JournalNote { Id = Guid.NewGuid(), TripId = trip.Id, UserId = user, ActivityId = dinner.Id, Notes = "Recuerdo" });
        db.TripExpenses.Add(new TripExpense { Id = Guid.NewGuid(), TripId = trip.Id, UserId = user, ActivityId = dinner.Id, Amount = 123 });
        foreach (var owner in new[] { ItineraryItemOwner.Traveler, ItineraryItemOwner.Yuku })
            db.Reservations.Add(new Reservation { Id = Guid.NewGuid(), TripId = trip.Id, Owner = owner,
                Title = "Manual", LocationName = "", Address = "", Notes = "Personal", City = "", ConfirmationCode = "" });
        await db.SaveChangesAsync();

        var changed = await service.PreviewAsync(Sample(2, "21:00"), false, default);
        Assert.Equal(4, changed.Retained);
        Assert.Equal(2, (await service.PublishAsync(changed, null, default)).Revision);
        Assert.Equal(new TimeOnly(21, 0), (await db.Reservations.SingleAsync(r => r.Id == dinner.Id)).StartsAt);
        Assert.Equal(trip.AccessPinHash, (await db.Trips.SingleAsync()).AccessPinHash);
        Assert.Equal(gardenIds, await db.Reservations.Where(r => r.Title == "Jardín").OrderBy(r => r.Date).Select(r => r.Id).ToArrayAsync());

        var moved = Sample(3, "17:00 y 20:00", edit: t =>
        {
            t["days"]![1]!["moments"]![2]!["food"] = Slot(t, 0, 3).DeepClone();
            t["days"]![0]!["moments"]![3]!["food"] = Slot(t, 0, 0).DeepClone();
            Slot(t, 1, 0, "places")["selections"]![0]!["id"] = "museum";
            Slot(t, 1, 0, "places")["selectedSnapshot"]![0]!["id"] = "museum";
        });
        var move = await service.PreviewAsync(moved, false, default);
        Assert.Equal((1, 1), (move.Added, move.Removed));
        await service.PublishAsync(move, null, default);
        var saved = await db.Reservations.SingleAsync(r => r.Id == dinner.Id);
        Assert.Equal(new DateOnly(2026, 11, 2), saved.Date);
        Assert.Contains("17:00 / 20:00", saved.Notes);
        Assert.False(saved.ReminderEnabled);
        Assert.Equal(ItineraryTimePrecision.PeriodOnly, saved.TimePrecision);

        var removed = Sample(4, edit: t => Slot(t, 0, 3)["selections"] = new JsonArray());
        await service.PublishAsync(await service.PreviewAsync(removed, false, default), null, default);
        Assert.False(await db.Reservations.AnyAsync(r => r.Id == dinner.Id));
        Assert.Equal(2, await db.Reservations.CountAsync(r => r.Title == "Manual" && r.Notes == "Personal"));
        Assert.Equal(dinner.Id, (await db.JournalNotes.SingleAsync()).ActivityId);
        Assert.Equal(123, (await db.TripExpenses.SingleAsync()).Amount);
        Assert.Equal("Documento", (await db.TravelDocuments.SingleAsync()).Title);
        Assert.Equal(RecommendationSignal.Saved, (await db.RecommendationInteractionSignals.SingleAsync()).Signal);
        Assert.Equal("Restaurante de catálogo", (await db.Recommendations.SingleAsync()).Title);
        Assert.Equal(result.TripId, (await db.Trips.SingleAsync()).Id);
        Assert.Equal(4, await db.TripSynchronizationWorks.CountAsync());
    }

    [Fact]
    public async Task Publication_rejects_stale_conflicting_reassigned_builder_and_archived_trips()
    {
        await using var db = Open();
        await SeedAsync(db);
        var service = Service(db);
        var p = await service.PreviewAsync(Sample(), false, default);
        await Assert.ThrowsAsync<ValidationException>(() => service.PublishAsync(p, "0000", default));
        await service.PublishAsync(p, "195672", default);
        Assert.False((await service.PublishAsync(p, null, default)).Changed);
        Assert.Single(db.YukuTripPublications);
        var other = await service.PreviewAsync(Sample(slug: "grupo-b"), false, default);
        await Assert.ThrowsAsync<ValidationException>(() => service.PublishAsync(other, "195672", default));
        await Assert.ThrowsAsync<ValidationException>(() => service.PreviewAsync(Sample(1, "21:00"), false, default));
        var stale = await service.PreviewAsync(Sample(4, "22:00"), false, default);
        var newer = await service.PreviewAsync(Sample(3), false, default);
        Assert.False((await service.PublishAsync(newer, null, default)).Changed);
        await Assert.ThrowsAsync<ValidationException>(() => service.PublishAsync(stale, null, default));
        await Assert.ThrowsAsync<ValidationException>(() => service.PreviewAsync(Sample(2), false, default));
        Assert.Single(db.TripSynchronizationWorks);
        Assert.Equal(2, await db.YukuTripPublications.CountAsync());
        var trip = await db.Trips.SingleAsync();
        trip.ExperienceMode = ExperienceMode.SelfServiceBuilder;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ValidationException>(() => service.PreviewAsync(Sample(4), false, default));
        trip.ExperienceMode = ExperienceMode.CuratedPremium;
        trip.IsArchived = true;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ValidationException>(() => service.PreviewAsync(Sample(4), false, default));
        trip.IsArchived = false;
        trip.AppUserId = Guid.NewGuid();
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ValidationException>(() => service.PreviewAsync(Sample(4), false, default));
    }

    [Fact]
    public async Task Repeated_visits_with_ambiguous_moves_are_blocked_and_cancellation_keeps_the_visit()
    {
        await using var db = Open();
        await SeedAsync(db);
        var service = Service(db);
        await service.PublishAsync(await service.PreviewAsync(Sample(), true, default), "195672", default);
        var original = await db.Reservations.SingleAsync(r => r.Title == "Cena");
        Assert.Equal("CODE", original.ConfirmationCode);
        var ambiguous = Sample(2, edit: t =>
        {
            for (var i = 0; i < 2; i++)
            {
                t["days"]![i]!["moments"]![1]!["places"] = Slot(t, i, 0, "places").DeepClone();
                t["days"]![i]!["moments"]![0]!["places"] = Slot(t, i, 2, "places").DeepClone();
            }
        });
        await Assert.ThrowsAsync<ValidationException>(() => service.PreviewAsync(ambiguous, false, default));
        var cancellation = Sample(2, edit: t =>
            Slot(t, 0, 3)["selections"]![0]!["reservation"] = new JsonObject { ["mode"] = "none" });
        await service.PublishAsync(await service.PreviewAsync(cancellation, false, default), null, default);
        var item = await db.Reservations.SingleAsync(r => r.Id == original.Id);
        Assert.Equal(ScheduleItemKind.Recommendation, item.PlanningKind);
        Assert.Equal("", item.ConfirmationCode);
        Assert.Equal("", item.Notes);
        Assert.Equal(ItineraryTimePrecision.PeriodOnly, item.TimePrecision);
        Assert.DoesNotContain("PRIVATE", (await db.YukuTripPublications.OrderByDescending(p => p.PlanRevision).FirstAsync()).SnapshotJson);
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task PostgreSQL_parallel_publications_commit_once_and_failed_work_rolls_everything_back()
    {
        await using var pg = new PerformanceDatabase();
        await pg.InitializeAsync();
        await using var db = pg.Open();
        Assert.False(db.Database.HasPendingModelChanges());
        await SeedAsync(db);
        var service = Service(db);
        var p = await service.PreviewAsync(Sample(), false, default);
        async Task<YukuPublished> Publish(YukuPreview preview)
        {
            await using var context = pg.Open();
            return await Service(context).PublishAsync(preview, "195672", default);
        }

        Assert.Single(await Task.WhenAll(Publish(p), Publish(p)), x => x.Changed);
        var changed = await service.PreviewAsync(Sample(2, "21:00"), false, default);
        Assert.Single(await Task.WhenAll(Publish(changed), Publish(changed)), x => x.Changed);
        Assert.Equal(2, await db.TripSynchronizationWorks.CountAsync());
        Assert.Single(db.Trips);
        var dinner = await db.Reservations.AsNoTracking().SingleAsync(r => r.Title == "Cena");
        var next = await service.PreviewAsync(Sample(3, "22:00"), false, default);
        await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "TripSynchronizationWorks" ADD CONSTRAINT reject_new_work CHECK ("Revision" < 3)""");
        await Assert.ThrowsAsync<DbUpdateException>(() => Publish(next));
        Assert.Equal(dinner.StartsAt, (await db.Reservations.AsNoTracking().SingleAsync(r => r.Id == dinner.Id)).StartsAt);
        Assert.Equal(2, await db.YukuTripPublications.CountAsync());
        Assert.Equal(2, (await db.Trips.AsNoTracking().SingleAsync()).PlanRevision);
        await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "TripSynchronizationWorks" DROP CONSTRAINT reject_new_work""");
        Assert.Equal(3, (await Publish(next)).Revision);
        var shifted = Sample(4, edit: t =>
        {
            t["days"]![0]!["date"] = "2026-11-02";
            t["days"]![1]!["date"] = "2026-11-03";
            t["days"]![1]!["mode"] = "depart";
        });
        Assert.Equal(4, (await Publish(await service.PreviewAsync(shifted, false, default))).Revision);
        Assert.Equal(new DateOnly(2026, 11, 3), (await db.Reservations.SingleAsync(r => r.Type == ReservationType.Lodging)).EndsOn);
        Assert.Equal(new DateOnly(2026, 11, 2), (await db.Reservations.SingleAsync(r => r.Id == dinner.Id)).Date);
    }
}
