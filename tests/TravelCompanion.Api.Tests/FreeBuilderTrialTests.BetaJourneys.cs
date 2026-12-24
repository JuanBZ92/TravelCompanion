using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    private const string SetupPath = "/api/mobile/builder/setup";
    private const string ItemsPath = "/api/mobile/itinerary";
    private const string PlansPath = "/api/ai/day-plans";

    [Theory]
    [InlineData(7, true)]
    [InlineData(14, false)]
    [InlineData(14, true)]
    [InlineData(21, true)]
    public async Task Beta_journey_preserves_each_week_bases_fixed_plans_and_catalog_scope(int days, bool osaka)
    {
        await using var host = new InternalTestingFactory(null, plannerCatalog: !osaka, betaCatalog: osaka);
        var google = new PlannerGoogleCounter();
        await using var factory = host.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IGooglePlacesService>(google)));
        using var scope = factory.Services.CreateScope();
        var config = BetaConfiguration();
        await SeedBetaAsync(scope.ServiceProvider, config);
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var source = scope.ServiceProvider.GetRequiredService<IPlaceSource>();
        var catalog = (await source.ReadAsync(default)).Items.ToDictionary(p => PlaceSelection.IdFor(p.GooglePlaceId));
        var alias = $"V{days}";
        using var client = factory.CreateClient();
        var free = await LoginAsync(client, alias);
        client.DefaultRequestHeaders.Authorization = new("Bearer", free.Token);
        using (var logout = await client.PostAsync("/api/auth/logout", null)) logout.EnsureSuccessStatusCode();
        var owner = await SignInBetaAsync(client, config, alias);
        Assert.NotEqual(free.UserId, owner.UserId);
        Assert.Null(owner.TripId);
        var request = BetaTrip(days);
        var setup = await ConfigureBetaTripAsync(client, request);
        var revision = setup.Revision;
        var trip = setup.TripId!.Value;
        var fixedEvents = BetaEvents(request, days);
        foreach (var item in fixedEvents)
        {
            var saved = await SaveBetaPlanAsync(client, item with { ExpectedRevision = revision });
            Assert.Equal(item.TransferDestinationCity, saved.TransferDestinationCity);
            Assert.Equal(item.StartsAt, saved.StartsAt);
            Assert.Equal(item.EndsAt, saved.EndsAt);
            revision++;
        }
        if (days == 7)
        {
            // A manual visit without a fixed time is separate from the catalog activity.
            var walk = new ItineraryItemMutationRequest(null, null, "Paseo QA", request.ArrivalDate.AddDays(1),
                "morning", false, null, null, "Tokyo", null, null, null, null, null, revision, Guid.NewGuid().ToString("N"));
            var manual = await SaveBetaPlanAsync(client, walk);
            Assert.Equal(ItineraryItemSource.Manual, manual.ItemSource);
            Assert.False(manual.HasExactTime);
            Assert.Equal(walk.PeriodKey, manual.PeriodKey);
            revision++;
            var place = catalog.Single(p => p.Value.GooglePlaceId == "beta-v1-tokyo-marunouchi-01");
            var visit = new ItineraryItemMutationRequest(place.Key, null, place.Value.Name, request.ArrivalDate, "afternoon",
                false, null, null, "Tokyo", null, null, null, null, null, revision, Guid.NewGuid().ToString("N"));
            var saved = await SaveBetaPlanAsync(client, visit);
            Assert.Equal(ItineraryTimePrecision.PeriodOnly, saved.TimePrecision);
            Assert.Equal(place.Key, saved.RecommendationId);
            revision++;
        }
        var original = await ReadBetaScheduleAsync(client);
        Assert.Equal(revision, original.Revision);
        Assert.Equal(days == 7 ? 3 : fixedEvents.Length, original.Items.Count(x => x.Type != ReservationType.Lodging));
        Assert.Equal(request.Segments.Select(s => (s.HotelName!, s.StartsOn, (DateOnly?)s.EndsOn)),
            original.Items.Where(x => x.Type == ReservationType.Lodging).Select(x => (x.Title, x.Date, x.EndsOn)));
        await CheckBetaDatesAsync(client, db, request, original);
        await CheckInvalidBaseChangesAsync(client, request with { ExpectedRevision = revision });
        Assert.Equal(original.Items, (await ReadBetaScheduleAsync(client)).Items);
        if (days != 21)
        {
            var segments = request.Segments.ToArray();
            var index = days == 7 ? 0 : 1;
            segments[index] = segments[index] with { HotelName = segments[index].HotelName + " II" };
            request = request with { Segments = segments, ExpectedRevision = revision };
            setup = await ConfigureBetaTripAsync(client, request);
            Assert.Equal(trip, setup.TripId);
            revision = setup.Revision;
        }
        if (days == 14)
        {
            await CheckBetaDatesAsync(client, db, request, await ReadBetaScheduleAsync(client));
            var afternoon = original.Items.Single(i => i.TransferDestinationCity == "Osaka");
            await SaveBetaPlanAsync(client, fixedEvents[1] with
            {
                StartsAt = new(15, 5), EndsAt = new(15, 50), ExpectedRevision = revision,
                IdempotencyKey = Guid.NewGuid().ToString("N")
            }, afternoon.Id);
            revision++;
        }

        var schedule = await ReadBetaScheduleAsync(client);
        Assert.Equal(revision, schedule.Revision);
        await CheckBetaDatesAsync(client, db, request, schedule);
        for (var week = 0; week < days / 7; week++)
        {
            var start = request.ArrivalDate.AddDays(week * 7);
            var generation = new DayPlanRequest(trip, schedule.Revision, start, 7, Guid.NewGuid(),
                new("balanced", "medium", ["culture", "food"]), "en");
            var plan = await GenerateBetaWeekAsync(client, generation);
            CheckWeek(plan, start, schedule, request, catalog, osaka);
            if (week == 0 && days != 21)
            {
                var target = plan.Days.First().Stops.First();
                var replacement = await PostBetaAsync<DayPlanReplaceResponse>(client, PlansPath + "/replace",
                    new DayPlanReplaceRequest(plan.OperationId, trip, schedule.Revision, target.Id, Guid.NewGuid(), "en"));
                Assert.True(replacement.Replaced);
                Assert.DoesNotContain(replacement.Proposal.Days[0].Stops, s => s.RecommendationId == target.RecommendationId);
                CheckWeek(replacement.Proposal, start, schedule, request, catalog, osaka);
                plan = replacement.Proposal;
                if (days == 7)
                {
                    // Closing a proposal does not write to the itinerary. A subsequent generation gets its own ID.
                    var afterReplacement = await ReadBetaScheduleAsync(client);
                    Assert.Equal(schedule.Revision, afterReplacement.Revision);
                    Assert.Equal(schedule.Items, afterReplacement.Items);
                    plan = await GenerateBetaWeekAsync(client, generation with { OperationId = Guid.NewGuid() });
                    Assert.NotEqual(replacement.Proposal.OperationId, plan.OperationId);
                    CheckWeek(plan, start, schedule, request, catalog, osaka);
                }
            }
            var before = await ReadBetaScheduleAsync(client);
            Assert.Equal(schedule.Revision, before.Revision);
            Assert.Equal(schedule.Items, before.Items);
            var selected = plan.Days.First().Stops.First();
            var applied = await PostBetaAsync<DayPlanApplyResponse>(client, PlansPath + "/apply",
                new DayPlanApplyRequest(plan.OperationId, trip, schedule.Revision, Guid.NewGuid(), [selected.Id], "en"));
            Assert.Equal(selected.RecommendationId, Assert.Single(applied.Items).RecommendationId);
            Assert.Equal(schedule.Revision + 1, applied.Revision);
            using (var logout = await client.PostAsync("/api/auth/logout", null)) logout.EnsureSuccessStatusCode();
            var reopened = await SignInBetaAsync(client, config, alias);
            Assert.Equal(owner.UserId, reopened.UserId);
            Assert.Equal(trip, reopened.TripId);
            await AssertOwnerAsync(client, owner.UserId, trip);
            schedule = await ReadBetaScheduleAsync(client);
            Assert.Equal(trip, schedule.TripId);
            Assert.Equal(applied.Revision, schedule.Revision);
            Assert.Equal(before.Items.Count + 1, schedule.Items.Count);
            Assert.All(before.Items, item => Assert.Contains(item, schedule.Items));
            Assert.Single(schedule.Items, item => item.RecommendationId == selected.RecommendationId && item.Date == start);
            Assert.Single(schedule.Items, item => item.Id == applied.Items[0].Id);
            await CheckBetaDatesAsync(client, db, request, schedule);
        }
        if (days == 21)
        {
            var booking = schedule.Items.Single(i => i.Title == "Reserva QA");
            var moved = await SaveBetaPlanAsync(client, fixedEvents[^1] with
            {
                Date = request.DepartureDate, ExpectedRevision = schedule.Revision,
                IdempotencyKey = Guid.NewGuid().ToString("N")
            }, booking.Id);
            var after = await ReadBetaScheduleAsync(client);
            Assert.Equal(booking.Id, moved.Id);
            Assert.Equal(request.DepartureDate, moved.Date);
            Assert.Equal(schedule.Items.Count, after.Items.Count);
            Assert.All(schedule.Items.Where(i => i.Id != booking.Id), item => Assert.Contains(item, after.Items));
            await CheckBetaDatesAsync(client, db, request, after);
        }
        Assert.Equal(0, google.Calls);
    }

    [Fact]
    public async Task Beta_journey_applies_temporary_pace_and_interests_without_editing_the_itinerary()
    {
        await using var factory = new InternalTestingFactory(null, betaCatalog: true);
        using var scope = factory.Services.CreateScope();
        var config = BetaConfiguration();
        await SeedBetaAsync(scope.ServiceProvider, config);
        using var client = factory.CreateClient();
        await SignInBetaAsync(client, config, "V7");
        var setup = await ConfigureBetaTripAsync(client, BetaTrip(7));
        var date = setup.ArrivalDate!.Value;
        var request = new DayPlanRequest(setup.TripId!.Value, setup.Revision, date, 1, Guid.NewGuid(),
            new("relaxed", "medium", ["culture"]), "en");
        var relaxed = Assert.Single((await GenerateBetaWeekAsync(client, request)).Days);
        Assert.Equal(["morning", "midday", "afternoon"], relaxed.Stops.Select(stop => stop.PeriodKey));
        Assert.Contains(relaxed.Stops, stop => stop.Card.WhyItFits.Any(reason => reason.Contains("culture")));
        var active = Assert.Single((await GenerateBetaWeekAsync(client, request with
        {
            OperationId = Guid.NewGuid(), Preferences = new("efficient", "medium", ["food"])
        })).Days);
        Assert.Equal(["morning", "morning", "midday", "afternoon", "night"], active.Stops.Select(stop => stop.PeriodKey));
        Assert.Contains(active.Stops, stop => stop.Card.WhyItFits.Any(reason => reason.Contains("food")));
        Assert.DoesNotContain(active.Stops, stop => stop.Card.WhyItFits.Any(reason => reason.Contains("interest in culture")));
        var schedule = await ReadBetaScheduleAsync(client);
        Assert.Equal(setup.Revision, schedule.Revision);
        Assert.Equal(setup.Schedule!.Items, schedule.Items);
    }

    private static SaveBuilderTripSetupRequest BetaTrip(int days)
    {
        var start = days switch
        {
            7 => new DateOnly(2027, 5, 10), 14 => new DateOnly(2027, 6, 1),
            21 => new DateOnly(2027, 7, 1), _ => throw new ArgumentOutOfRangeException(nameof(days))
        };
        BuilderTripSetupSegmentDto Stay(string city, int first, int last, string hotel, string address) =>
            new(city, start.AddDays(first - 1), start.AddDays(last - 1), hotel, address);
        return new(start, start.AddDays(days - 1), "Asia/Tokyo", 0, days switch
        {
            7 => [Stay("Tokyo", 1, 7, "Sakura QA", "Base A Tokyo")],
            14 => [Stay("Tokyo", 1, 5, "Sakura QA", "Base A Tokyo"), Stay("Kyoto", 5, 10, "Kamo QA", "Base B Kyoto"),
                Stay("Osaka", 10, 14, "Namba QA", "Base C Osaka")],
            _ => [Stay("Tokyo", 1, 8, "Sakura QA", "Base A Tokyo"), Stay("Kyoto", 8, 15, "Kamo QA", "Base B Kyoto"),
                Stay("Osaka", 15, 18, "Namba QA", "Base C Osaka"), Stay("Tokyo", 18, 21, "Ueno QA", "Base D Tokyo")]
        });
    }

    private static ItineraryItemMutationRequest[] BetaEvents(SaveBuilderTripSetupRequest trip, int days)
    {
        ItineraryItemMutationRequest Fixed(int day, string city, int hour, int duration, string? destination = null)
        {
            var start = new TimeOnly(hour, 0);
            return new(null, null, destination is null ? "Reserva QA" : $"Tren QA {day}",
                trip.ArrivalDate.AddDays(day - 1), hour < 12 ? "morning" : hour < 18 ? "afternoon" : "night", true,
                start, start.AddMinutes(duration), city, null, null, null, null, null, 0, Guid.NewGuid().ToString("N"),
                Flexibility: ItineraryFlexibility.FixedByTraveler, DurationMinutes: duration, ReminderEnabled: false,
                TimeZoneId: "Asia/Tokyo", TransferDestinationCity: destination);
        }
        return days switch
        {
            7 => [Fixed(3, "Tokyo", 19, 90)],
            14 => [Fixed(5, "Tokyo", 9, 135, "Kyoto"), Fixed(10, "Kyoto", 15, 45, "Osaka")],
            21 => [Fixed(8, "Tokyo", 9, 135, "Kyoto"), Fixed(15, "Kyoto", 15, 45, "Osaka"),
                Fixed(18, "Osaka", 9, 150, "Tokyo"), Fixed(20, "Tokyo", 19, 90)],
            _ => throw new ArgumentOutOfRangeException(nameof(days))
        };
    }

    private static async Task<BuilderTripSetupDto> ConfigureBetaTripAsync(HttpClient client, SaveBuilderTripSetupRequest setup)
    {
        using var response = await client.PutAsJsonAsync(SetupPath, setup, JsonOptions);
        response.EnsureSuccessStatusCode();
        var saved = await response.Content.ReadFromJsonAsync<BuilderTripSetupDto>(JsonOptions);
        Assert.Equal(setup.ExpectedRevision + 1, saved!.Revision);
        Assert.Equal(setup.Segments, saved.Segments);
        return saved;
    }

    private static async Task<ScheduleItemDto> SaveBetaPlanAsync(HttpClient client, ItineraryItemMutationRequest item, Guid? id = null)
    {
        using var response = id.HasValue ? await client.PatchAsJsonAsync($"{ItemsPath}/{id}", item, JsonOptions)
            : await client.PostAsJsonAsync(ItemsPath, item, JsonOptions);
        response.EnsureSuccessStatusCode();
        var saved = await response.Content.ReadFromJsonAsync<ItineraryItemMutationResponse>(JsonOptions);
        Assert.True(saved!.Success);
        Assert.Equal(item.ExpectedRevision + 1, saved.Revision);
        Assert.NotNull(saved.Item);
        return saved.Item;
    }

    private static async Task<T> PostBetaAsync<T>(HttpClient client, string path, object payload)
    {
        using var response = await client.PostAsJsonAsync(path, payload, JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions))!;
    }

    private static async Task<DayPlanResponse> GenerateBetaWeekAsync(HttpClient client, DayPlanRequest request)
    {
        var plan = await PostBetaAsync<DayPlanResponse>(client, PlansPath, request);
        Assert.Equal(request.TripId, plan.TripId);
        Assert.Equal(request.OperationId, plan.OperationId);
        Assert.Equal(request.ExpectedRevision, plan.BasedOnRevision);
        return plan;
    }

    private static async Task<TripScheduleDto> ReadBetaScheduleAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<TripScheduleDto>("/api/me/schedule", JsonOptions))!;

    private static async Task CheckInvalidBaseChangesAsync(HttpClient client, SaveBuilderTripSetupRequest request)
    {
        var start = request.ArrivalDate;
        var end = request.DepartureDate;
        foreach (var invalid in new[]
        {
            request with { Segments = [new("Tokyo", start, start.AddDays(2)), new("Kyoto", start.AddDays(4), end)] },
            request with { Segments = [new("Tokyo", start, start.AddDays(3)), new("Kyoto", start.AddDays(2), end)] },
            request with { DepartureDate = start.AddDays(1), Segments = [new("Tokyo", start, start.AddDays(1))] }
        })
        {
            using var rejected = await client.PutAsJsonAsync(SetupPath, invalid, JsonOptions);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        var read = await client.GetFromJsonAsync<BuilderTripSetupDto>(SetupPath, JsonOptions);
        Assert.Equal(request.ExpectedRevision, read!.Revision);
        Assert.Equal(request.Segments, read.Segments);
    }

    private static async Task CheckBetaDatesAsync(HttpClient client, TravelCompanionDbContext db,
        SaveBuilderTripSetupRequest request, TripScheduleDto schedule)
    {
        var setup = await client.GetFromJsonAsync<BuilderTripSetupDto>(SetupPath, JsonOptions);
        Assert.Equal(schedule.TripId, setup!.TripId);
        Assert.Equal(schedule.Revision, setup.Revision);
        Assert.Equal(request.Segments, setup.Segments);
        Assert.Equal(request.ArrivalDate, schedule.StartsOn);
        Assert.Equal(request.DepartureDate, schedule.EndsOn);
        Assert.Equal("Asia/Tokyo", schedule.TimeZoneId);
        var dates = Enumerable.Range(0, request.DepartureDate.DayNumber - request.ArrivalDate.DayNumber + 1)
            .Select(request.ArrivalDate.AddDays).ToArray();
        var days = await db.TripDayPlans.AsNoTracking().Where(day => day.TripId == schedule.TripId)
            .OrderBy(d => d.Date).ToArrayAsync();
        Assert.Equal(dates, days.Select(day => day.Date));
        foreach (var day in days)
        {
            var stay = request.Segments.Last(s => day.Date >= s.StartsOn && day.Date <= s.EndsOn);
            Assert.Equal((stay.City, stay.HotelName, stay.HotelAddress), (day.City, day.HotelBase, day.BaseAddress));
        }
        if (dates.Length == 14)
        {
            var options = await client.GetFromJsonAsync<DayPlanOptionsDto>(PlansPath + "/options", JsonOptions);
            Assert.Equal(schedule.Revision, options!.Revision);
            foreach (var date in dates[6..8])
                Assert.Equal(["Kyoto"], Assert.Single(options.CityDays, day => day.Date == date).Cities);
        }
    }

    private static void CheckWeek(DayPlanResponse plan, DateOnly start, TripScheduleDto schedule,
        SaveBuilderTripSetupRequest request, IReadOnlyDictionary<Guid, YukuCatalogItem> catalog, bool osaka)
    {
        Assert.Equal(Enumerable.Range(0, 7).Select(start.AddDays), plan.Days.Select(d => d.Date));
        var ids = schedule.Items.Select(i => i.RecommendationId).OfType<Guid>().ToHashSet();
        foreach (var day in plan.Days)
        {
            var cities = request.Segments.Where(s => day.Date >= s.StartsOn && day.Date <= s.EndsOn)
                .Select(s => s.City).ToArray();
            Assert.Equal(cities, day.Cities);
            Assert.Equal(["afternoon", "midday", "morning", "night"],
                day.Stops.Select(stop => stop.PeriodKey).Concat(day.MissingMoments).Order());
            if (!osaka && cities.SequenceEqual(["Osaka"])) Assert.Empty(day.Stops);
            else Assert.NotEmpty(day.Stops);
            var transfer = schedule.Items.SingleOrDefault(i => i.Date == day.Date && i.TransferDestinationCity != null);
            if (transfer is not null)
            {
                if (transfer.StartsAt >= new TimeOnly(15, 0))
                    Assert.Contains(day.Stops, stop => catalog[stop.RecommendationId].City == transfer.City);
                if (osaka || transfer.TransferDestinationCity != "Osaka")
                    Assert.Contains(day.Stops, stop => catalog[stop.RecommendationId].City == transfer.TransferDestinationCity);
                else
                    Assert.All(new[] { "afternoon", "night" }, moment => Assert.Contains(moment, day.MissingMoments));
            }
            TimeOnly? previousEnd = null;
            YukuCatalogItem? previous = null;
            foreach (var stop in day.Stops)
            {
                Assert.True(ids.Add(stop.RecommendationId));
                var location = catalog[stop.RecommendationId];
                Assert.Contains(location.City, cities);
                Assert.Equal(location.GooglePlaceId, stop.Card.ProviderPlaceId);
                Assert.DoesNotContain(request.Segments, s => s.HotelName == stop.Card.Title);
                Assert.NotEqual("hotel", location.Kind);
                var interest = location.Kind == "restaurant" ? "food" : "culture";
                Assert.Contains(stop.Card.WhyItFits, reason => reason.Contains($"interest in {interest}", StringComparison.OrdinalIgnoreCase));
                var from = TimeOnly.Parse(stop.Card.StartTime!, CultureInfo.InvariantCulture);
                var to = TimeOnly.Parse(stop.Card.EndTime!, CultureInfo.InvariantCulture);
                Assert.True(to > from);
                if (previous is not null)
                {
                    Assert.True(previousEnd < from, $"No travel time between {previous.Name} and {location.Name} on {day.Date}");
                    if (previous.City == location.City)
                    {
                        // The synthetic districts in each city fit within a five-kilometre diameter.
                        var km = FreeMapPreviewService.CalculateDistanceKm(previous.Lat, previous.Lng, location.Lat, location.Lng);
                        Assert.InRange(km, 0m, 5m);
                    }
                    else
                    {
                        Assert.NotNull(transfer);
                        Assert.Equal((previous.City, location.City), (transfer.City, transfer.TransferDestinationCity));
                        Assert.True(previousEnd <= transfer.StartsAt && from >= transfer.EndsAt);
                    }
                }
                previous = location;
                previousEnd = to;
                foreach (var item in schedule.Items.Where(i => i.Date == day.Date && i.HasExactTime))
                {
                    Assert.True(to <= item.StartsAt || from >= item.EndsAt);
                    if (item.TransferDestinationCity is not null)
                        Assert.Equal(to <= item.StartsAt ? item.City : item.TransferDestinationCity, location.City);
                }
            }
        }
    }
}
