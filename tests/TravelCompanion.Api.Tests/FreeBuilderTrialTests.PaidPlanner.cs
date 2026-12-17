using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(123)]
    public Task Paid_planner_uses_only_the_selected_trips_catalog_and_keeps_fixed_times(int catalogSize) =>
        CheckPaidPlannerAsync(null, catalogSize);

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_paid_planner_replays_one_selected_idea_after_losing_the_apply_response()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await CheckPaidPlannerAsync(database.ConnectionString, 123);
    }

    private static async Task CheckPaidPlannerAsync(string? connection, int catalogSize)
    {
        await using var host = new InternalTestingFactory(connection, plannerCatalog: catalogSize > 3);
        var google = new PlannerGoogleCounter();
        await using var factory = host.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<IGooglePlacesService>(google);
            if (catalogSize == 0) services.AddSingleton<IPlaceSource>(new SyntheticPlaces([]));
        }));
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<TravelCompanionDbContext>();
        const string pin = "691452";
        await DatabaseSeeder.SeedAsync(db, services.GetRequiredService<IPasswordHasher<AppUser>>(),
            services.GetRequiredService<IPasswordHasher<BuilderAccessGrant>>(), pin);
        var catalog = await services.GetRequiredService<IPlaceSource>().ReadAsync(default);
        Assert.Equal(catalogSize, catalog.Items.Count);
        var ids = catalog.Items.Select(place => PlaceSelection.IdFor(place.GooglePlaceId)).ToHashSet();
        using var client = factory.CreateClient();
        using var login = await client.PostAsJsonAsync("/api/auth/pin-login", new PinLoginRequestDto(pin));
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.Equal(SessionAccessMode.Builder, session!.AccessMode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);
        var start = new DateOnly(2027, 5, 10);
        var transfer = start.AddDays(3);
        var last = start.AddDays(6);
        using var setup = await client.PutAsJsonAsync("/api/mobile/builder/setup",
            new SaveBuilderTripSetupRequest(start, last, "Asia/Tokyo", 0,
            [
                new("Tokyo", start, transfer, "Sakura QA", "Base A, Tokyo"),
                new("Kyoto", transfer, last, "Kamo QA", "Base B, Kyoto")
            ]), JsonOptions);
        setup.EnsureSuccessStatusCode();
        var trip = await db.Trips.AsNoTracking().SingleAsync();
        var free = new Trip
        {
            Id = Guid.NewGuid(), DestinationId = trip.DestinationId, AppUserId = session.UserId,
            TravelerName = "Free", StartsOn = start, EndsOn = last, ExperienceMode = ExperienceMode.SelfServiceBuilder,
            BuilderSegmentsJson = trip.BuilderSegmentsJson
        };
        db.AddRange(free, new BuilderAccessGrant
        {
            Id = Guid.NewGuid(), AppUserId = session.UserId, DestinationId = free.DestinationId, TripId = free.Id,
            IsTrial = true, FreePolicy = FreeAccessPolicy.PersistentFree, TrialEditingStartedAtUtc = DateTimeOffset.UtcNow
        });
        Reservation Fixed(string title, DateOnly date, TimeOnly from, TimeOnly to) => new()
        {
            Id = Guid.NewGuid(), TripId = trip.Id, Title = title, Date = date, City = "Tokyo", LocationName = title,
            StartsAt = from, EndsAt = to, TimeZoneId = "Asia/Tokyo", TimePrecision = ItineraryTimePrecision.Exact,
            Flexibility = ItineraryFlexibility.FixedByTraveler, Address = "", ConfirmationCode = "", Notes = ""
        };
        db.AddRange(Fixed("Train", transfer, new(9, 0), new(11, 15)), Fixed("Visit", start, new(15, 30), new(17, 0)));
        await db.SaveChangesAsync();

        var originals = await db.Reservations.AsNoTracking().Where(r => r.TripId == trip.Id).ToListAsync();
        var hotels = await db.TripDayPlans.AsNoTracking().Where(d => d.TripId == trip.Id)
            .OrderBy(d => d.Date).Select(d => d.HotelBase).ToListAsync();
        Assert.Equal(Enumerable.Repeat("Sakura QA", 3).Concat(Enumerable.Repeat("Kamo QA", 4)), hotels);
        const string plans = "/api/ai/day-plans";
        var options = await client.GetFromJsonAsync<DayPlanOptionsDto>(plans + "/options", JsonOptions);
        Assert.True(options!.Enabled);
        Assert.Contains(7, options.DayCounts);
        var request = new DayPlanRequest(trip.Id, options.Revision, start, 7, Guid.NewGuid(),
            new("balanced", "medium", ["culture"]), "en");
        using var generated = await client.PostAsJsonAsync(plans, request, JsonOptions);
        generated.EnsureSuccessStatusCode();
        var plan = await generated.Content.ReadFromJsonAsync<DayPlanResponse>(JsonOptions);
        Assert.Equal(Enumerable.Range(0, 7).Select(start.AddDays), plan!.Days.Select(d => d.Date));
        Assert.Equal(["Tokyo", "Kyoto"], plan.Days[3].Cities);
        Assert.All(plan.Days, day => Assert.All(day.Stops, stop =>
            Assert.Contains(day.Cities, city => stop.Place!.StartsWith(city, StringComparison.Ordinal))));
        Assert.Contains("morning", plan.Days[3].MissingMoments);
        Assert.Contains("afternoon", plan.Days[0].MissingMoments);
        var stops = plan.Days.SelectMany(d => d.Stops).ToList();
        Assert.Equal(stops.Count, stops.Select(stop => stop.RecommendationId).Distinct().Count());
        Assert.All(stops, stop => Assert.Contains(stop.RecommendationId, ids));
        Assert.All(plan.Days, day => Assert.Equal(4, day.Stops.Count + day.MissingMoments.Count));
        Assert.Equal(catalogSize > 3 ? 26 : catalogSize, stops.Count);
        Assert.Equal(0, google.Calls);
        Assert.Equal(originals.Count, await db.Reservations.CountAsync());
        Assert.Equal(trip.PlanRevision, (await db.Trips.AsNoTracking().SingleAsync(t => t.Id == trip.Id)).PlanRevision);
        if (catalogSize <= 3) return;

        var target = plan.Days[0].Stops[0];
        using var replaced = await client.PostAsJsonAsync(plans + "/replace",
            new DayPlanReplaceRequest(plan.OperationId, trip.Id, options.Revision, target.Id, Guid.NewGuid(), "en"), JsonOptions);
        replaced.EnsureSuccessStatusCode();
        var alternative = await replaced.Content.ReadFromJsonAsync<DayPlanReplaceResponse>(JsonOptions);
        Assert.True(alternative!.Replaced);
        var picked = alternative.Proposal.Days[0].Stops[0];
        Assert.Equal(target.PeriodKey, picked.PeriodKey);
        Assert.Contains(picked.RecommendationId, ids);
        Assert.DoesNotContain(stops, stop => stop.RecommendationId == picked.RecommendationId);
        Assert.Equal(originals.Count, await db.Reservations.CountAsync());
        var apply = new DayPlanApplyRequest(plan.OperationId, trip.Id, options.Revision, Guid.NewGuid(), [picked.Id], "en");
        using var lost = await client.PostAsJsonAsync(plans + "/apply", apply, JsonOptions);
        lost.EnsureSuccessStatusCode();
        using var retry = await client.PostAsJsonAsync(plans + "/apply", apply, JsonOptions);
        retry.EnsureSuccessStatusCode();
        var result = await retry.Content.ReadFromJsonAsync<DayPlanApplyResponse>(JsonOptions);
        Assert.Equal(options.Revision + 1, result!.Revision);
        Assert.Equal(picked.RecommendationId, Assert.Single(result.Items).RecommendationId);
        var saved = await db.Reservations.AsNoTracking().ToListAsync();
        Assert.Equal(originals.Count + 1, saved.Count);
        Assert.Equal(ItineraryItemSource.YukuRecommendation, Assert.Single(saved, r => r.ClientMutationId == picked.Id).ItemSource);
        foreach (var original in originals)
            Assert.Contains(saved, r => r.Id == original.Id && r.Title == original.Title && r.Date == original.Date
                && r.EndsOn == original.EndsOn && r.StartsAt == original.StartsAt && r.EndsAt == original.EndsAt);
        Assert.Single(await db.PlanningApplicationReceipts.ToListAsync());
        Assert.Equal(hotels, await db.TripDayPlans.AsNoTracking().Where(d => d.TripId == trip.Id)
            .OrderBy(d => d.Date).Select(d => d.HotelBase).ToListAsync());

        var selectedFree = await SelectAsync(client, free.Id);
        Assert.Equal(SessionAccessMode.FreeMapPreview, selectedFree.AccessMode);
        using var denied = await client.PostAsJsonAsync(plans + "/apply", apply, JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var preview = await client.PostAsJsonAsync(plans,
            request with { OperationId = Guid.NewGuid(), TripId = free.Id, ExpectedRevision = free.PlanRevision, DayCount = 3 }, JsonOptions);
        preview.EnsureSuccessStatusCode();
        var limited = await preview.Content.ReadFromJsonAsync<DayPlanResponse>(JsonOptions);
        Assert.Equal("Demo A", Assert.Single(limited!.Days.SelectMany(d => d.Stops)).Card.Title);
        Assert.False(await db.Reservations.AnyAsync(r => r.TripId == free.Id));
        Assert.Equal(0, google.Calls);
    }

    private sealed class PlannerGoogleCounter : IGooglePlacesService
    {
        public int Calls { get; private set; }
        public Task<IReadOnlyList<RecommendationDto>> SearchAsync(Guid destinationId, PlaceSearchRequest request, CancellationToken ct)
        { Calls++; return Task.FromResult<IReadOnlyList<RecommendationDto>>([]); }
        public Task<IReadOnlyList<PlaceSuggestionDto>> AutocompleteAsync(PlaceAutocompleteRequest request, CancellationToken ct)
        { Calls++; return Task.FromResult<IReadOnlyList<PlaceSuggestionDto>>([]); }
        public Task<RecommendationDto?> DetailsAsync(Guid destinationId, PlaceDetailsRequest request, CancellationToken ct)
        { Calls++; return Task.FromResult<RecommendationDto?>(null); }
    }
}
