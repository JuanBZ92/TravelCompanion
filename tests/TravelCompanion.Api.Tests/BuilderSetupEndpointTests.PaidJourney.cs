using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class BuilderSetupEndpointTests
{
    private static readonly JsonSerializerOptions JourneyJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly DateOnly Arrival = new(2027, 5, 10);
    private static readonly DateOnly Transfer = Arrival.AddDays(3);
    private static readonly DateOnly Departure = Arrival.AddDays(6);

    private static SaveBuilderTripSetupRequest JapanTrip() => new(Arrival, Departure, "Asia/Tokyo", 0,
    [
        new("Tokyo", Arrival, Transfer, "Sakura QA", "Base A, Tokyo"),
        new("Kyoto", Transfer, Departure, "Kamo QA", "Base B, Kyoto")
    ]);

    private static async Task<AuthSessionDto> LoginPaidAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/pin-login", new PinLoginRequestDto("1111"));
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<AuthSessionDto>(JourneyJson);
        Assert.NotNull(session);
        Assert.Equal(SessionAccessMode.Builder, session.AccessMode);
        Assert.Equal(ExperienceMode.SelfServiceBuilder, session.ExperienceMode);
        Assert.True(session.Capabilities is { CanEditItinerary: true, CanViewFullMap: true, CanSearchGooglePlaces: true });
        client.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);
        return session;
    }

    private static async Task<BuilderTripSetupDto> CreateJapanTripAsync(HttpClient client)
    {
        using var response = await client.PutAsJsonAsync("/api/mobile/builder/setup", JapanTrip(), JourneyJson);
        response.EnsureSuccessStatusCode();
        var setup = await response.Content.ReadFromJsonAsync<BuilderTripSetupDto>(JourneyJson);
        Assert.True(setup is { IsConfigured: true, TripId: not null });
        return setup;
    }

    private static async Task<ItineraryItemMutationResponse> AddPlanAsync(
        HttpClient client, ItineraryItemMutationRequest plan)
    {
        using var response = await client.PostAsJsonAsync("/api/mobile/itinerary", plan, JourneyJson);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<ItineraryItemMutationResponse>(JourneyJson);
        Assert.True(result is { Success: true, Item: not null });
        return result;
    }

    [Fact]
    public async Task Paid_base_edits_keep_the_same_trip_and_reject_a_stale_itinerary()
    {
        await using var factory = new BuilderApiFactory();
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        await LoginPaidAsync(client);
        var original = await CreateJapanTripAsync(client);
        const string url = "/api/mobile/builder/setup";
        var updated = JapanTrip() with
        {
            ExpectedRevision = original.Revision,
            Segments = [
                original.Segments[0] with { HotelName = "Sakura II" },
                original.Segments[1] with { EndsOn = Departure.AddDays(-1) },
                new("Osaka", Departure, Departure, "Hotel QA")
            ]
        };
        using var saved = await client.PutAsJsonAsync(url, updated, JourneyJson);
        saved.EnsureSuccessStatusCode();
        var changed = await saved.Content.ReadFromJsonAsync<BuilderTripSetupDto>(JourneyJson);
        Assert.Equal(updated.Segments, changed!.Segments);

        using var stale = await client.PutAsJsonAsync(url, JapanTrip() with { ExpectedRevision = original.Revision }, JourneyJson);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var afterConflict = await client.GetFromJsonAsync<BuilderTripSetupDto>(url, JourneyJson);
        Assert.Equal(changed.Revision, afterConflict!.Revision);
        Assert.Equal(updated.Segments, afterConflict.Segments);

        var remove = JapanTrip() with
        {
            ExpectedRevision = changed.Revision,
            Segments = [changed.Segments[0], new("Kyoto", Transfer, Departure)]
        };
        using var removed = await client.PutAsJsonAsync(url, remove, JourneyJson);
        removed.EnsureSuccessStatusCode();
        var restored = await client.GetFromJsonAsync<BuilderTripSetupDto>(url, JourneyJson);
        Assert.Equal(original.TripId, restored!.TripId);
        Assert.Equal(original.Revision + 2, restored.Revision);
        Assert.Equal(remove.Segments, restored.Segments);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(91)]
    public async Task Paid_inclusive_date_bounds_are_supported(int days)
    {
        await using var factory = new BuilderApiFactory();
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        await LoginPaidAsync(client);
        var last = Arrival.AddDays(days - 1);
        var request = new SaveBuilderTripSetupRequest(Arrival, last, "Asia/Tokyo", 0, [new("Tokyo", Arrival, last)]);
        using var saved = await client.PutAsJsonAsync("/api/mobile/builder/setup", request, JourneyJson);
        saved.EnsureSuccessStatusCode();
        var setup = await saved.Content.ReadFromJsonAsync<BuilderTripSetupDto>(JourneyJson);
        Assert.Equal(Arrival, setup!.ArrivalDate);
        Assert.Equal(last, setup.DepartureDate);
        Assert.Equal(request.Segments, setup.Segments);
    }

    private static ItineraryItemMutationRequest TokyoTrain(DateOnly date, int revision) =>
        new(null, null, "Tren Tokyo–Kyoto", date, "morning",
            true, new TimeOnly(9, 0), new TimeOnly(11, 15), "Tokyo", "Tokyo Station", null,
            "Andén de prueba", null, null, revision, Guid.NewGuid().ToString("N"),
            DurationMinutes: 135, ReminderEnabled: true, TimeZoneId: "Asia/Tokyo");

    [Fact]
    public async Task Paid_pin_keeps_both_hotels_and_one_train_after_lost_reply_and_new_login()
    {
        await using var factory = new BuilderApiFactory();
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        var first = await LoginPaidAsync(client);
        Assert.Null(first.TripId);
        Assert.True(first.Capabilities!.RequiresTripSetup);

        var setup = await CreateJapanTripAsync(client);
        var train = TokyoTrain(Transfer, setup.Revision);

        // The server completed the write, but the client never consumed its response.
        using (var lost = await client.PostAsJsonAsync("/api/mobile/itinerary", train, JourneyJson))
            lost.EnsureSuccessStatusCode();
        var replay = await AddPlanAsync(client, train);
        Assert.Equal(setup.Revision + 1, replay.Revision);

        // A shorter, otherwise valid trip must not silently remove the saved transfer.
        var shortened = new SaveBuilderTripSetupRequest(Arrival, Transfer.AddDays(-1), "Asia/Tokyo",
            replay.Revision, [new("Tokyo", Arrival, Transfer.AddDays(-1))]);
        using var rejected = await client.PutAsJsonAsync("/api/mobile/builder/setup", shortened, JourneyJson);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        using var logout = await client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        using var reopened = factory.CreateClient();
        var next = await LoginPaidAsync(reopened);
        Assert.Equal(first.UserId, next.UserId);
        Assert.Equal(setup.TripId, next.TripId);
        Assert.False(next.Capabilities!.RequiresTripSetup);

        var restored = await reopened.GetFromJsonAsync<BuilderTripSetupDto>("/api/mobile/builder/setup", JourneyJson);
        Assert.Equal(Arrival, restored!.ArrivalDate);
        Assert.Equal(Departure, restored.DepartureDate);
        Assert.Equal(JapanTrip().Segments, restored.Segments);
        var schedule = await reopened.GetFromJsonAsync<TripScheduleDto>("/api/me/schedule", JourneyJson);
        Assert.Equal(setup.TripId, schedule!.TripId);
        Assert.Equal(replay.Revision, schedule.Revision);
        Assert.Equal(2, schedule.Items.Count(x => x.Type == ReservationType.Lodging));
        var item = Assert.Single(schedule.Items, x => x.Type != ReservationType.Lodging);
        Assert.Equal(replay.Item!.Id, item.Id);
        Assert.Equal(train.Title, item.Title);
        Assert.Equal(Transfer, item.Date);
        Assert.Equal(train.StartsAt, item.StartsAt);
        Assert.Equal(train.EndsAt, item.EndsAt);
        Assert.Equal(135, item.DurationMinutes);
        Assert.Equal("Asia/Tokyo", item.TimeZoneId);
        Assert.False(item.ReminderEnabled); // A timed plan alone is not a reservation.
        Assert.Equal(ItineraryItemOwner.Traveler, item.Owner);
        Assert.Equal(ItineraryItemSource.Manual, item.ItemSource);
    }

    [Fact]
    public async Task Paid_Tokyo_train_emits_one_automatic_reminder_while_reserved()
    {
        await using var factory = new BuilderApiFactory();
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        await LoginPaidAsync(client);
        // The reminders endpoint only returns future alerts. Keep this trip ahead of its real clock.
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(4));
        using var setupResponse = await client.PutAsJsonAsync("/api/mobile/builder/setup",
            new SaveBuilderTripSetupRequest(date, date, "Asia/Tokyo", 0, [new("Tokyo", date, date)]), JourneyJson);
        setupResponse.EnsureSuccessStatusCode();
        var setup = await setupResponse.Content.ReadFromJsonAsync<BuilderTripSetupDto>(JourneyJson);
        var train = TokyoTrain(date, setup!.Revision) with { IsPersonalReservation = true, ReminderEnabled = false };
        var created = await AddPlanAsync(client, train);
        var id = created.Item!.Id;
        const string reminders = "/api/notifications/reminders?locale=es";
        var alerts = await client.GetFromJsonAsync<ReservationReminderDto[]>(reminders, JourneyJson);
        var startUtc = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var notice = Assert.Single(alerts!);
        Assert.Equal(id, notice.ReservationId);
        Assert.Equal(startUtc.AddMinutes(-90), notice.NotifyAtUtc);
        Assert.Equal(notice.NotifyAtUtc, created.Item.ReminderAtUtc);
        Assert.Contains("90 minutos", notice.Body);

        using var update = await client.PatchAsJsonAsync($"/api/mobile/itinerary/{id}", train with
        {
            ExpectedRevision = created.Revision, IdempotencyKey = Guid.NewGuid().ToString("N"), IsPersonalReservation = false
        }, JourneyJson);
        update.EnsureSuccessStatusCode();
        var schedule = await client.GetFromJsonAsync<TripScheduleDto>("/api/me/schedule", JourneyJson);
        var edited = Assert.Single(schedule!.Items);
        Assert.Equal(id, edited.Id);
        Assert.False(edited.ReminderEnabled);
        Assert.Equal("Asia/Tokyo", edited.TimeZoneId);
        Assert.Equal(date, edited.Date);
        Assert.Equal(train.StartsAt, edited.StartsAt);
        Assert.Equal(train.EndsAt, edited.EndsAt);
        Assert.Equal(135, edited.DurationMinutes);
        Assert.Empty((await client.GetFromJsonAsync<ReservationReminderDto[]>(reminders, JourneyJson))!);
    }

    [Fact]
    public async Task Paid_search_prefers_the_catalog_and_saves_the_external_fallback_as_a_distinct_source()
    {
        await using var factory = new BuilderApiFactory();
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        await LoginPaidAsync(client);
        var setup = await CreateJapanTripAsync(client);
        var museumId = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
            db.Recommendations.Add(new Recommendation
            {
                Id = museumId, DestinationId = await db.Destinations.Select(d => d.Id).SingleAsync(),
                Title = "Museo Sakura QA", Neighborhood = "Tokyo", Category = "Museum",
                Description = "Cerámica", PriceLevel = "low", Latitude = 35.68m, Longitude = 139.76m
            });
            await db.SaveChangesAsync();
        }

        async Task<IReadOnlyList<RecommendationDto>> SearchAsync(string query, bool includeGoogle)
        {
            using var response = await client.PostAsJsonAsync("/api/mobile/places/search-page?page=1",
                new PlaceSearchRequest(query, City: "Tokyo", IncludeGoogle: includeGoogle), JourneyJson);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<PagedResultDto<RecommendationDto>>(JourneyJson))!.Items;
        }

        var museum = Assert.Single(await SearchAsync("Museo Sakura", true));
        Assert.Equal(museumId, museum.Id);
        Assert.Equal("YUKU", museum.Provider);
        Assert.Equal(0, factory.GooglePlaces.SearchCount);
        Assert.Empty(await SearchAsync("Ramen Nube", false));
        Assert.Equal(0, factory.GooglePlaces.SearchCount);
        var fallback = Assert.Single(await SearchAsync("Ramen Nube", true));
        Assert.Equal(1, factory.GooglePlaces.SearchCount);
        Assert.Equal("Google", fallback.Provider);
        Assert.False(string.IsNullOrWhiteSpace(fallback.ProviderPlaceId));

        var visit = await AddPlanAsync(client, new(museum.Id, null, museum.Title, Arrival, "afternoon",
            false, null, null, "Tokyo", null, null, null, null, null, setup.Revision, Guid.NewGuid().ToString("N")));
        var dinner = await AddPlanAsync(client, new(null, fallback.ProviderPlaceId, "Cena QA", Arrival, "night",
            false, null, null, "Tokyo", null, null, null, null, null, visit.Revision, Guid.NewGuid().ToString("N")));
        var schedule = await client.GetFromJsonAsync<TripScheduleDto>("/api/me/schedule", JourneyJson);
        Assert.Equal(2, schedule!.Items.Count(x => x.Type != ReservationType.Lodging));
        var local = Assert.Single(schedule.Items, i => i.Id == visit.Item!.Id);
        Assert.Equal(museumId, local.RecommendationId);
        Assert.Equal(ItineraryItemSource.YukuRecommendation, local.ItemSource);
        var external = Assert.Single(schedule.Items, i => i.Id == dinner.Item!.Id);
        Assert.Equal(ItineraryItemSource.GooglePlace, external.ItemSource);
        Assert.Null(external.RecommendationId);
        Assert.Equal(fallback.ProviderPlaceId, external.ProviderPlaceId);
        Assert.Equal("Cena QA", external.Title);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(91)]
    public async Task Invalid_dates_leave_paid_access_ready_for_setup(int departureOffset)
    {
        await using var factory = new BuilderApiFactory();
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        await LoginPaidAsync(client);
        var end = Arrival.AddDays(departureOffset);
        using var response = await client.PutAsJsonAsync("/api/mobile/builder/setup",
            new SaveBuilderTripSetupRequest(Arrival, end, "Asia/Tokyo", 0, [new("Tokyo", Arrival, end)]), JourneyJson);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var state = await client.GetFromJsonAsync<BuilderTripSetupDto>("/api/mobile/builder/setup", JourneyJson);
        Assert.False(state!.IsConfigured);
        Assert.Null(state.TripId);
        Assert.Empty(state.Segments);
    }
}
