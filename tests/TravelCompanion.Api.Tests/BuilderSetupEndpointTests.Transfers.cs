using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Api.Data;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class BuilderSetupEndpointTests
{
    private const string PlannerPath = "/api/ai/day-plans";

    private static ItineraryItemMutationRequest TransferTrain(int revision) =>
        TokyoTrain(Transfer, revision) with { TransferDestinationCity = "Kyoto" };

    private static async Task<DayPlanResponse> GenerateTransferDayAsync(HttpClient client, Guid tripId, int revision)
    {
        using var response = await client.PostAsJsonAsync(PlannerPath,
            new DayPlanRequest(tripId, revision, Transfer, 1, Guid.NewGuid(), new("balanced", "medium", []), "en"), JourneyJson);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DayPlanResponse>(JourneyJson))!;
    }

    [Fact]
    public async Task Transfer_requires_a_shared_day_a_route_an_unambiguous_interval_and_a_current_grant()
    {
        await using var factory = new BuilderApiFactory();
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        await LoginPaidAsync(client);
        var setup = await CreateJapanTripAsync(client);
        var train = TransferTrain(setup.Revision);
        foreach (var invalid in new[]
        {
            train with { Date = Arrival }, train with { Date = Departure.AddDays(1) },
            train with { City = null }, train with { City = "Kyoto", TransferDestinationCity = "Tokyo" },
            train with { TransferDestinationCity = "Osaka" }, train with { TransferDestinationCity = "Tokyo" },
            train with { TimeZoneId = "Europe/Madrid" }, train with { UseExactTime = false },
            train with { StartsAt = new(9, 0, 30), EndsAt = new(11, 15, 30) },
            train with { EndsAt = null, DurationMinutes = null }, train with { EndsAt = null, DurationMinutes = -1 },
            train with { EndsAt = null, DurationMinutes = 900 }, train with { EndsAt = new(8, 0), DurationMinutes = null },
            train with { EndsAt = train.StartsAt, DurationMinutes = 0 }, train with { DurationMinutes = 136 }
        })
        {
            using var rejected = await client.PostAsJsonAsync("/api/mobile/itinerary", invalid, JourneyJson);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }

        var valid = train with { City = " tokyo ", TransferDestinationCity = " kyoto ", EndsAt = null, TimeZoneId = null };
        var saved = await AddPlanAsync(client, valid);
        var replay = await AddPlanAsync(client, valid);
        Assert.Equal(saved.Item!.Id, replay.Item!.Id);
        Assert.Equal(setup.Revision + 1, replay.Revision);
        var second = TransferTrain(saved.Revision) with { StartsAt = new(12, 0), EndsAt = new(14, 15) };
        using var duplicate = await client.PostAsJsonAsync("/api/mobile/itinerary", second, JourneyJson);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        using var wrong = await client.PatchAsJsonAsync($"/api/mobile/itinerary/{saved.Item.Id}",
            second with { Date = Arrival }, JourneyJson);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        const string url = "/api/mobile/builder/setup";
        var update = JapanTrip() with { ExpectedRevision = saved.Revision };
        foreach (var invalid in new[]
        {
            update with { Segments = [new("Tokyo", Arrival, Departure)] },
            update with { Segments = [update.Segments[0], update.Segments[1] with { City = "Osaka" }] },
            update with { Segments = [update.Segments[0], new("Kyoto", Transfer, Transfer), new("Tokyo", Transfer, Departure)] },
            update with { TimeZoneId = "Europe/Madrid" }
        })
        {
            using var refused = await client.PutAsJsonAsync(url, invalid, JourneyJson);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal("transfer_conflict", (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }
        using var accepted = await client.PutAsJsonAsync(url, update with
        {
            Segments = [update.Segments[0], update.Segments[1] with { HotelName = "Kamo QA 2" }]
        }, JourneyJson);
        accepted.EnsureSuccessStatusCode();
        using var fresh = factory.CreateClient();
        await LoginPaidAsync(fresh);
        var restored = await fresh.GetFromJsonAsync<BuilderTripSetupDto>(url, JourneyJson);
        var schedule = await fresh.GetFromJsonAsync<TripScheduleDto>("/api/me/schedule", JourneyJson);
        Assert.Equal(saved.Revision + 1, restored!.Revision);
        Assert.Equal("Kyoto", Assert.Single(restored.Schedule!.Items, x => x.Type != ReservationType.Lodging).TransferDestinationCity);
        var item = Assert.Single(schedule!.Items, x => x.Type != ReservationType.Lodging);
        Assert.Equal(saved.Item.Id, item.Id);
        Assert.Equal(("Tokyo", "Kyoto", "Asia/Tokyo"), (item.City, item.TransferDestinationCity, item.TimeZoneId));
        Assert.Equal(Transfer, item.Date);
        Assert.Equal(train.StartsAt, item.StartsAt);
        Assert.Equal(train.EndsAt, item.EndsAt);
        Assert.Equal(train.DurationMinutes, item.DurationMinutes);
        Assert.Equal(ItineraryFlexibility.FixedByTraveler, item.Flexibility);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var day = await db.TripDayPlans.SingleAsync(day => day.Date == Transfer);
        Assert.Equal("Kamo QA 2", day.HotelBase);
        (await db.BuilderAccessGrants.SingleAsync()).RevokedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        using var denied = await fresh.PatchAsJsonAsync($"/api/mobile/itinerary/{item.Id}",
            second with { ExpectedRevision = restored.Revision }, JourneyJson);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task Transfer_restricts_generation_replacement_and_application_until_moved_or_unmarked()
    {
        await using var factory = new BuilderApiFactory(DayPlanTestWorld.Source);
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        await LoginPaidAsync(client);
        var setup = await CreateJapanTripAsync(client);
        var trip = setup.TripId!.Value;
        var train = await AddPlanAsync(client, TransferTrain(setup.Revision) with { DurationMinutes = null });
        Assert.Equal(135, train.Item!.DurationMinutes);
        var path = $"/api/mobile/itinerary/{train.Item.Id}";
        var morning = await GenerateTransferDayAsync(client, trip, train.Revision);
        var day = Assert.Single(morning.Days);
        Assert.Contains("morning", day.MissingMoments);
        var lunch = Assert.Single(day.Stops, stop => stop.PeriodKey == "midday");
        Assert.All(day.Stops, stop => Assert.StartsWith("Kyoto", stop.Card.Title));
        var request = new DayPlanReplaceRequest(morning.OperationId, trip, train.Revision, lunch.Id, Guid.NewGuid(), "en");
        using var replacement = await client.PostAsJsonAsync(PlannerPath + "/replace", request, JourneyJson);
        replacement.EnsureSuccessStatusCode();
        var changed = (await replacement.Content.ReadFromJsonAsync<DayPlanReplaceResponse>(JourneyJson))!;
        Assert.True(changed.Replaced);
        var next = Assert.Single(changed.Proposal.Days[0].Stops, stop => stop.PeriodKey == "midday");
        Assert.NotEqual(lunch.RecommendationId, next.RecommendationId);
        Assert.StartsWith("Kyoto", next.Card.Title);

        var afternoon = TransferTrain(train.Revision) with
        {
            PeriodKey = "afternoon", StartsAt = new(15, 0), EndsAt = new(15, 45), DurationMinutes = null
        };
        using var move = await client.PatchAsJsonAsync(path, afternoon, JourneyJson);
        move.EnsureSuccessStatusCode();
        var moved = (await move.Content.ReadFromJsonAsync<ItineraryItemMutationResponse>(JourneyJson))!;
        Assert.Equal(45, moved.Item!.DurationMinutes);
        var stale = new DayPlanApplyRequest(morning.OperationId, trip, moved.Revision, Guid.NewGuid(), [next.Id]);
        using var refused = await client.PostAsJsonAsync(PlannerPath + "/apply", stale, JourneyJson);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        using var outdated = await client.PostAsJsonAsync(PlannerPath + "/replace", request with
        {
            StopId = next.Id, ExpectedRevision = moved.Revision, MutationId = Guid.NewGuid(),
            ExpectedProposalRevision = changed.Proposal.ProposalRevision
        }, JourneyJson);
        Assert.Equal(HttpStatusCode.Conflict, outdated.StatusCode);
        var current = await GenerateTransferDayAsync(client, trip, moved.Revision);
        var newDay = Assert.Single(current.Days);
        Assert.Contains(newDay.Stops, stop => stop.PeriodKey == "morning");
        Assert.All(newDay.Stops, stop => Assert.StartsWith(
            stop.PeriodKey is "morning" or "midday" ? "Tokyo" : "Kyoto", stop.Card.Title));
        var idea = Assert.Single(newDay.Stops, stop => stop.PeriodKey == "afternoon");
        var apply = new DayPlanApplyRequest(current.OperationId, trip, moved.Revision, Guid.NewGuid(), [idea.Id]);
        using var applied = await client.PostAsJsonAsync(PlannerPath + "/apply", apply, JourneyJson);
        applied.EnsureSuccessStatusCode();
        var saved = (await applied.Content.ReadFromJsonAsync<DayPlanApplyResponse>(JourneyJson))!;
        var visit = Assert.Single(saved.Items);
        Assert.Equal("Kyoto", visit.City);
        Assert.True(visit.StartsAt >= moved.Item.EndsAt);
        using var replay = await client.PostAsJsonAsync(PlannerPath + "/apply", apply, JourneyJson);
        replay.EnsureSuccessStatusCode();
        Assert.Equal(visit.Id, Assert.Single((await replay.Content.ReadFromJsonAsync<DayPlanApplyResponse>(JourneyJson))!.Items).Id);

        using var clear = await client.PatchAsJsonAsync(path, TokyoTrain(Transfer, saved.Revision), JourneyJson);
        clear.EnsureSuccessStatusCode();
        var ordinary = (await clear.Content.ReadFromJsonAsync<ItineraryItemMutationResponse>(JourneyJson))!;
        Assert.Null(ordinary.Item!.TransferDestinationCity);
        var unrestricted = await GenerateTransferDayAsync(client, trip, ordinary.Revision);
        var ordinaryLunch = Assert.Single(unrestricted.Days[0].Stops, stop => stop.PeriodKey == "midday");
        Assert.StartsWith("Tokyo", ordinaryLunch.Card.Title);
        var restored = await client.GetFromJsonAsync<TripScheduleDto>("/api/me/schedule", JourneyJson);
        Assert.Equal(2, restored!.Items.Count(x => x.Type != ReservationType.Lodging));
        Assert.Contains(restored.Items, item => item.Id == visit.Id);
        Assert.Contains(restored.Items, item => item.Id == train.Item.Id && item.TransferDestinationCity is null);
        Assert.Empty(factory.GooglePlaces.AutocompleteCalls);
        Assert.Empty(factory.GooglePlaces.DetailsCalls);
        Assert.Equal(0, factory.GooglePlaces.SearchCount);
    }

    [Fact]
    public async Task Transfer_blocks_partial_overlap_allows_arrival_boundary_and_delete_reopens_the_day()
    {
        await using var factory = new BuilderApiFactory(DayPlanTestWorld.Source);
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        await LoginPaidAsync(client);
        var setup = await CreateJapanTripAsync(client);
        var trip = setup.TripId!.Value;
        var saved = await AddPlanAsync(client, TransferTrain(setup.Revision) with
        {
            StartsAt = new(10, 45), EndsAt = new(13, 0), ReminderEnabled = false
        });
        const string reminders = "/api/notifications/reminders?locale=en";
        var before = await client.GetFromJsonAsync<ReservationReminderDto[]>(reminders, JourneyJson);
        Assert.All(before!, reminder => Assert.Null(reminder.ReservationId));
        var proposal = await GenerateTransferDayAsync(client, trip, saved.Revision);
        Assert.Equal(before, await client.GetFromJsonAsync<ReservationReminderDto[]>(reminders, JourneyJson));
        var day = Assert.Single(proposal.Days);
        Assert.Contains("morning", day.MissingMoments); // The 10:30 visit would cross departure.
        var lunch = Assert.Single(day.Stops, stop => stop.PeriodKey == "midday");
        Assert.Equal("13:00", lunch.Card.StartTime);
        Assert.StartsWith("Kyoto", lunch.Card.Title);
        using var removed = await client.DeleteAsync($"/api/mobile/itinerary/{saved.Item!.Id}?expectedRevision={saved.Revision}");
        removed.EnsureSuccessStatusCode();
        var revision = (await removed.Content.ReadFromJsonAsync<ItineraryItemMutationResponse>(JourneyJson))!.Revision;
        using var stale = await client.PostAsJsonAsync(PlannerPath + "/apply",
            new DayPlanApplyRequest(proposal.OperationId, trip, revision, Guid.NewGuid(), [lunch.Id]), JourneyJson);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var newDay = Assert.Single((await GenerateTransferDayAsync(client, trip, revision)).Days);
        Assert.StartsWith("Tokyo", Assert.Single(newDay.Stops, stop => stop.PeriodKey == "morning").Card.Title);
        var stays = (await client.GetFromJsonAsync<TripScheduleDto>("/api/me/schedule", JourneyJson))!.Items;
        Assert.Equal(2, stays.Count);
        Assert.All(stays, x => Assert.Equal(ReservationType.Lodging, x.Type));
        Assert.Equal(before, await client.GetFromJsonAsync<ReservationReminderDto[]>(reminders, JourneyJson));
    }

    [Fact]
    public async Task Transfer_does_not_fill_destination_gaps_from_the_departure_catalog_or_google()
    {
        var catalog = await DayPlanTestWorld.Source.ReadAsync(CancellationToken.None);
        await using var factory = new BuilderApiFactory(new SyntheticPlaces(
            catalog.Items.Where(item => item.City == "Tokyo").ToArray()));
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        await LoginPaidAsync(client);
        var setup = await CreateJapanTripAsync(client);
        var saved = await AddPlanAsync(client, TransferTrain(setup.Revision));
        var proposal = await GenerateTransferDayAsync(client, setup.TripId!.Value, saved.Revision);
        var day = Assert.Single(proposal.Days);
        Assert.Empty(day.Stops);
        Assert.Equal(["morning", "midday", "afternoon", "night"], day.MissingMoments);
        Assert.Empty(factory.GooglePlaces.AutocompleteCalls);
        Assert.Empty(factory.GooglePlaces.DetailsCalls);
        Assert.Equal(0, factory.GooglePlaces.SearchCount);
    }
}
