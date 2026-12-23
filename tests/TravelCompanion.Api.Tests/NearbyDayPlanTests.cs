using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed class NearbyDayPlanTests
{
    private static TravelCompanionDbContext Database() => new(new DbContextOptionsBuilder<TravelCompanionDbContext>()
        .UseInMemoryDatabase($"nearby-{Guid.NewGuid():N}").Options);

    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(true, 3)]
    [InlineData(false, 0)]
    [InlineData(false, 2)]
    [InlineData(false, 3)]
    [InlineData(false, 8)]
    public async Task Only_real_available_places_are_returned_even_when_no_restaurants_exist(bool free, int available)
    {
        await using var db = Database();
        var world = await DayPlanTestWorld.SeedAsync(db, trial: free, perCity: available);
        var places = await TokyoVisits(db);
        var request = world.Request(pace: "efficient") with { ThreeNearbyIdeas = true, Locale = "en" };
        var proposal = await DayPlanTestWorld.Service(db).GenerateAsync(world.Access(), request, default);
        var day = Assert.Single(proposal.Days);
        Assert.Equal(Math.Min(available, 3), day.Stops.Count);
        Assert.Equal(3 - day.Stops.Count, day.MissingMoments.Count);
        Assert.Equal(day.Stops.Count, day.Stops.Select(stop => stop.RecommendationId).Distinct().Count());
        Assert.All(day.Stops, stop => Assert.Contains(places, place => place.Id == stop.RecommendationId));
        if (available >= 3)
        {
            Assert.Equal(["morning", "midday", "afternoon"], day.Stops.Select(stop => stop.PeriodKey));
            Assert.Equal("Midday", day.Stops[1].Card.Subtitle);
        }
        Assert.Empty(await db.Reservations.ToListAsync());
        Assert.Equal(available == 0 ? 0 : 1, await db.AssistantUsageLeases.CountAsync(lease => lease.CompletedAtUtc != null));
    }

    [Theory]
    [InlineData(true, "relaxed")]
    [InlineData(true, "efficient")]
    [InlineData(false, "balanced")]
    [InlineData(false, "efficient")]
    public async Task Three_per_day_does_not_consume_unused_places_or_bypass_free_limits(bool free, string pace)
    {
        await using var db = Database();
        var world = await DayPlanTestWorld.SeedAsync(db, trial: free, perCity: 9);
        var service = DayPlanTestWorld.Service(db);
        var request = world.Request(3, pace) with { ThreeNearbyIdeas = true };
        var proposal = await service.GenerateAsync(world.Access(), request, default);
        Assert.Equal(3, proposal.Days.Count);
        Assert.All(proposal.Days, day => Assert.Equal(3, day.Stops.Count));
        Assert.Equal(9, proposal.Days.SelectMany(day => day.Stops).Select(stop => stop.RecommendationId).Distinct().Count());
        if (free)
        {
            Assert.Equal(2, proposal.TrialAccess!.DayImprovementsRemaining);
            var denied = await Assert.ThrowsAsync<DayPlanException>(() => service.GenerateAsync(world.Access(),
                request with { OperationId = Guid.NewGuid(), StartDate = request.StartDate.AddDays(1) }, default));
            Assert.Equal(403, denied.StatusCode);
        }
        var stale = await Assert.ThrowsAsync<DayPlanException>(() => service.GenerateAsync(world.Access(),
            request with { ThreeNearbyIdeas = false }, default));
        Assert.Equal("operation", stale.Code);
        Assert.Single(await db.AssistantUsageLeases.ToListAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Hotel_or_a_group_of_nearby_visits_takes_precedence_over_a_distant_high_rating(bool withHotel)
    {
        await using var db = Database();
        var world = await DayPlanTestWorld.SeedAsync(db, perCity: 5);
        var places = await TokyoVisits(db);
        places[0].Latitude += .2m;
        places[0].Rating = 5;
        places[1].Latitude += .001m;
        places[2].Latitude += .002m;
        places[3].Latitude += .003m;
        places[4].Latitude += .004m;
        if (withHotel)
            world.Trip.BuilderSegmentsJson = JsonSerializer.Serialize(new BuilderTripSetupSegmentDto[]
            {
                new("Tokyo", world.Trip.StartsOn, world.Trip.EndsOn, "Hotel", "Street", 35.665m, 139.77m)
            });
        await db.SaveChangesAsync();
        var response = await DayPlanTestWorld.Service(db).GenerateAsync(world.Access(),
            world.Request() with { ThreeNearbyIdeas = true }, default);
        var day = Assert.Single(response.Days);
        Assert.Equal(3, day.Stops.Count);
        Assert.DoesNotContain(day.Stops, stop => stop.RecommendationId == places[0].Id);
        Assert.All(day.Stops, stop => Assert.True(stop.Card.DistanceKm is <= 2));
        if (withHotel) Assert.Equal(places[1].Id, day.Stops[0].RecommendationId);
    }

    [Fact]
    public async Task Flexible_hours_leave_the_only_possible_visit_time_available_to_a_limited_venue()
    {
        await using var db = Database();
        var world = await DayPlanTestWorld.SeedAsync(db, perCity: 3);
        var places = await TokyoVisits(db);
        places[0].OpeningHours = "10:00-14:00";
        places[1].OpeningHours = "10:00-11:30";
        places[1].Latitude += .01m;
        places[2].OpeningHours = "15:00-17:00";
        await db.SaveChangesAsync();
        var response = await DayPlanTestWorld.Service(db).GenerateAsync(world.Access(),
            world.Request() with { ThreeNearbyIdeas = true }, default);
        var day = Assert.Single(response.Days);
        Assert.Equal([places[1].Id, places[0].Id, places[2].Id], day.Stops.Select(stop => stop.RecommendationId));
        Assert.Empty(day.MissingMoments);
    }

    [Fact]
    public async Task A_transfer_limits_time_and_city_and_a_new_closure_blocks_applying_the_batch()
    {
        await using var db = Database();
        var world = await DayPlanTestWorld.SeedAsync(db, perCity: 3);
        var date = world.Trip.StartsOn.AddDays(3);
        world.Trip.BuilderSegmentsJson = JsonSerializer.Serialize(new BuilderTripSetupSegmentDto[]
        {
            new("Tokyo", world.Trip.StartsOn, date), new("Kyoto", date, world.Trip.EndsOn)
        });
        db.Reservations.Add(new Reservation
        {
            Id = Guid.NewGuid(), TripId = world.Trip.Id, City = "Tokyo", Title = "Transfer", LocationName = "Train",
            Type = ReservationType.Event, Date = date, StartsAt = new(12, 0), EndsAt = new(16, 0),
            TransferDestinationCity = "Kyoto", Address = "", ConfirmationCode = "", Notes = "",
            TimePrecision = ItineraryTimePrecision.Exact
        });
        await db.SaveChangesAsync();
        var service = DayPlanTestWorld.Service(db);
        var proposal = await service.GenerateAsync(world.Access(),
            world.Request() with { ThreeNearbyIdeas = true, StartDate = date }, default);
        var day = Assert.Single(proposal.Days);
        Assert.Equal(3, day.Stops.Count);
        Assert.Empty(day.MissingMoments);
        Assert.All(day.Stops, stop =>
        {
            var time = TimeOnly.Parse(stop.Card.StartTime!);
            Assert.True(time < new TimeOnly(12, 0) || time >= new TimeOnly(16, 0));
            Assert.StartsWith(time < new TimeOnly(12, 0) ? "Tokyo" : "Kyoto", stop.Card.Title);
        });
        var changedId = day.Stops[^1].RecommendationId;
        var changed = await db.Recommendations.SingleAsync(place => place.Id == changedId);
        changed.OpeningHours = "03:00-05:00";
        await db.SaveChangesAsync();
        var stale = await Assert.ThrowsAsync<DayPlanException>(() => service.ApplyAsync(world.Access(),
            new(proposal.OperationId, world.Trip.Id, 0, Guid.NewGuid(), day.Stops.Select(stop => stop.Id).ToList()), default));
        Assert.Equal("stale", stale.Code);
        Assert.Single(await db.Reservations.ToListAsync());
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task PostgreSql_reopens_the_saved_nearby_proposal_and_applies_one_selection_once()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var seed = database.Open();
        var world = await DayPlanTestWorld.SeedAsync(seed, trial: true);
        var request = world.Request(3, "efficient") with { ThreeNearbyIdeas = true };
        var proposal = await DayPlanTestWorld.Service(seed).GenerateAsync(world.Access(), request, default);
        Assert.All(proposal.Days, day => Assert.Equal(3, day.Stops.Count));
        await using var db = database.Open();
        var service = DayPlanTestWorld.Service(db);
        var replay = await service.GenerateAsync(world.Access(), request, default);
        Assert.Equal(JsonSerializer.Serialize(proposal), JsonSerializer.Serialize(replay));
        var visit = replay.Days[0].Stops[1];
        var save = new DayPlanApplyRequest(replay.OperationId, world.Trip.Id, 0, Guid.NewGuid(), [visit.Id]);
        var first = await service.ApplyAsync(world.Access(), save, default);
        var repeated = await service.ApplyAsync(world.Access(), save, default);
        Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(repeated));
        var saved = await db.Reservations.SingleAsync();
        Assert.Equal(visit.RecommendationId, saved.RecommendationId);
        Assert.Equal(TimeOnly.Parse(visit.Card.StartTime!), saved.StartsAt);
        Assert.Single(await db.AssistantUsageLeases.ToListAsync());
    }

    [Fact]
    public async Task Free_excludes_locked_aliases_closed_places_dietary_conflicts_and_fixed_bookings()
    {
        await using var db = Database();
        var world = await DayPlanTestWorld.SeedAsync(db, trial: true, perCity: 7);
        world.User.TravelPreferenceProfile!.DietaryRestrictions = ["vegan"];
        var places = await TokyoVisits(db);
        places[0].IsFreePreview = false;
        places[1].AccessLevel = ContentAccessLevel.AdminOnly;
        places[2].Category = "Food";
        places[2].Tags = ["restaurant", "food"];
        places[3].OpeningHours = "01:00-03:00";
        places[4].OpeningHours = "12:00-14:00";
        places[5].ProviderPlaceId = places[6].ProviderPlaceId = "shared-id";
        db.Reservations.Add(new Reservation
        {
            Id = Guid.NewGuid(), TripId = world.Trip.Id, City = "Tokyo", Title = "Fixed", LocationName = "Event",
            Type = ReservationType.Event, Date = DayPlanTestWorld.Start, StartsAt = new(12, 0), EndsAt = new(14, 0),
            Address = "", ConfirmationCode = "", Notes = "", TimePrecision = ItineraryTimePrecision.Exact
        });
        await db.SaveChangesAsync();
        var proposal = await DayPlanTestWorld.Service(db).GenerateAsync(world.Access(),
            world.Request() with { ThreeNearbyIdeas = true }, default);
        var only = Assert.Single(Assert.Single(proposal.Days).Stops);
        Assert.Contains(only.RecommendationId, new[] { places[5].Id, places[6].Id });
        Assert.NotEqual("midday", only.PeriodKey);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Changing_one_visit_preserves_the_other_two_and_saves_only_the_explicit_selection(bool free)
    {
        await using var db = Database();
        var world = await DayPlanTestWorld.SeedAsync(db, trial: free, perCity: 5);
        await TokyoVisits(db);
        var service = DayPlanTestWorld.Service(db);
        var original = world.Request() with { ThreeNearbyIdeas = true };
        var plan = await service.GenerateAsync(world.Access(), original, default);
        var before = Assert.Single(plan.Days).Stops;
        var replace = new DayPlanReplaceRequest(plan.OperationId, plan.TripId, 0, before[1].Id, Guid.NewGuid());
        var result = await service.ReplaceAsync(world.Access(), replace, default);
        var after = Assert.Single(result.Proposal.Days).Stops;
        Assert.True(result.Replaced);
        Assert.Equal(3, after.Count);
        Assert.Equal(JsonSerializer.Serialize(before[0]), JsonSerializer.Serialize(after[0]));
        Assert.Equal(JsonSerializer.Serialize(before[2]), JsonSerializer.Serialize(after[2]));
        Assert.Equal("midday", after[1].PeriodKey);
        Assert.DoesNotContain(before, stop => stop.RecommendationId == after[1].RecommendationId);
        Assert.Empty(await db.Reservations.ToListAsync());
        var save = new DayPlanApplyRequest(plan.OperationId, plan.TripId, 0, Guid.NewGuid(), [after[1].Id, after[2].Id]);
        var applied = await service.ApplyAsync(world.Access(), save, default);
        Assert.True(applied.Applied);
        Assert.Equal(2, applied.Items.Count);
        var saved = await db.Reservations.Select(item => item.RecommendationId).ToArrayAsync();
        Assert.Equal(2, saved.Length);
        Assert.Contains(after[1].RecommendationId, saved);
        Assert.Contains(after[2].RecommendationId, saved);
        Assert.Single(await db.AssistantUsageLeases.ToListAsync());
    }

    private static async Task<List<Recommendation>> TokyoVisits(TravelCompanionDbContext db)
    {
        var places = await db.Recommendations.Where(item => item.Neighborhood.Contains("Tokyo")).OrderBy(p => p.Title).ToListAsync();
        for (var index = 0; index < places.Count; index++)
        {
            places[index].Title = $"Tokyo museum {index}";
            places[index].Category = "Culture";
            places[index].Tags = ["museum", "culture"];
        }
        await db.SaveChangesAsync();
        return places;
    }
}
