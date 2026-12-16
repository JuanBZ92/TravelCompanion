using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class YukuTripEndpointTests
{
    private const string CatalogPath = "/api/integrations/yuku/v1/catalog/sync";
    private static readonly string CatalogKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    private static readonly YukuCatalogItem Food = new("ChIJramen", "Sakura Ramen", "Tokyo", "restaurant",
        35.681236m, 139.767125m, ["ramen"], "Ramen", "Ramen", "Cena", "Dinner", "Reservar", "Book", "¥2000", true, 4, 5, Free: true);
    private static readonly YukuCatalogItem Hotel = new("ChIJhotel", "Sakura Inn", "Tokyo", "hotel", 35.681m, 139.767m);
    private static YukuCatalogBatch Batch(int minute = 0) =>
        new(DateTimeOffset.UnixEpoch.AddDays(20000).AddMinutes(minute), [Food, Hotel], []);

    private static HttpRequestMessage CatalogRequest(YukuCatalogBatch batch, int offset = 0, string? key = null,
        string purpose = "yuku.catalog.v1") =>
        SignedRequest(JsonSerializer.SerializeToUtf8Bytes(batch, Options), offset, key ?? CatalogKey, CatalogPath, purpose);

    private static async Task<YukuCatalogResult> SendCatalog(HttpClient client, YukuCatalogBatch batch)
    {
        using var request = CatalogRequest(batch);
        using var result = await client.SendAsync(request);
        result.EnsureSuccessStatusCode();
        Assert.True(result.Headers.CacheControl?.NoStore);
        return (await result.Content.ReadFromJsonAsync<YukuCatalogResult>())!;
    }

    [Fact]
    public async Task Catalog_requires_a_distinct_key_and_rejects_bad_batches_before_writing()
    {
        foreach (var key in new[] { null, SigningKey, "invalid" })
        {
            await using var disabled = new Factory(SigningKey, catalogKey: key);
            using var http = disabled.CreateClient();
            await Reject(http, CatalogRequest(Batch()), HttpStatusCode.ServiceUnavailable, "integration_disabled");
        }

        await using var factory = new Factory(SigningKey, catalogKey: CatalogKey);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await YukuTripSyncTests.SeedAsync(db);
        foreach (var request in new[] { CatalogRequest(Batch(), -360), CatalogRequest(Batch(), key: SigningKey),
                     CatalogRequest(Batch(), purpose: "yuku.publish.v1") })
            await Reject(client, request, HttpStatusCode.Unauthorized, "invalid_signature");
        var bad = SignedRequest("""{"private":"PRIVATE"}"""u8.ToArray(), 0, CatalogKey, CatalogPath, "yuku.catalog.v1");
        await Reject(client, bad, HttpStatusCode.BadRequest, "invalid_request");
        var big = SignedRequest(new byte[4 * 1024 * 1024 + 1], 0, CatalogKey, CatalogPath, "yuku.catalog.v1");
        await Reject(client, big, HttpStatusCode.RequestEntityTooLarge, "payload_too_large");
        foreach (var batch in new[] { Batch() with { Items = [Food, Food] },
                     Batch() with { Items = [Food, Hotel with { Lat = 0 }] },
                     Batch() with { RemovedPlaceIds = [Food.GooglePlaceId] },
                     Batch() with { SourceUpdatedAtUtc = DateTimeOffset.UtcNow.AddHours(1) } })
            await Reject(client, CatalogRequest(batch), HttpStatusCode.UnprocessableEntity, "invalid_catalog");
        Assert.Empty(db.Recommendations.IgnoreQueryFilters());
        Assert.Empty(db.YukuCatalogVersions);
    }

    [Fact]
    public async Task Catalog_protects_manual_places_and_preserves_packages_on_excel_adoption()
    {
        await using var factory = new Factory(catalogKey: CatalogKey);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await YukuTripSyncTests.SeedAsync(db);
        var destination = (await db.Destinations.SingleAsync()).Id;
        var package = new TravelPackage { Id = Guid.NewGuid(), DestinationId = destination,
            Name = "Special", Slug = "special", Description = "", Currency = "USD" };
        var original = Guid.NewGuid();
        db.Recommendations.AddRange(
            new Recommendation { Id = original, DestinationId = destination, ExternalId = "legacy",
                Title = "Old", Description = "", Neighborhood = "", Category = "Food",
                ProviderPlaceId = Food.GooglePlaceId, SourceName = YukuJapanRecommendationImportService.BilingualSourceName,
                AccessLevel = ContentAccessLevel.Paid, Packages = [package] },
            new Recommendation { Id = Guid.NewGuid(), DestinationId = destination, Title = "Manual",
                Description = "", Neighborhood = "", Category = "Hotel", ProviderPlaceId = Hotel.GooglePlaceId,
                AccessLevel = ContentAccessLevel.AdminOnly });
        db.FreeMapCities.Add(new FreeMapCity { Id = Guid.NewGuid(), DestinationId = destination, CitySlug = "tokyo",
            IsEnabled = true, DisplayName = "Tokyo", CenterLatitude = Food.Lat, CenterLongitude = Food.Lng, FreeRadiusKm = 2 });
        await db.SaveChangesAsync();
        var first = await SendCatalog(client, Batch());
        Assert.Equal(new YukuCatalogResult(0, 1, 0, 1, false), first);
        db.ChangeTracker.Clear();
        var adopted = await db.Recommendations.Include(r => r.Packages).SingleAsync(r => r.Id == original);
        Assert.Equal("legacy", adopted.ExternalId);
        Assert.Equal(Food.Name, adopted.Title);
        Assert.Equal(ContentAccessLevel.Paid, adopted.AccessLevel);
        Assert.Equal(package.Id, Assert.Single(adopted.Packages).Id);
        Assert.Equal("Dinner", RecommendationPresentation.ToDto(adopted, locale: "en").Description);
        Assert.Equal("Manual", (await db.Recommendations.SingleAsync(r => r.Id != original)).Title);
        var map = await scope.ServiceProvider.GetRequiredService<FreeMapPreviewService>().GetCityAsync("tokyo");
        Assert.Empty(map!.Markers);
        var changes = await SendCatalog(client, Batch(1) with { Items = [], RemovedPlaceIds = [Hotel.GooglePlaceId] });
        Assert.Equal(1, changes.Protected);
        Assert.Equal(2, await db.Recommendations.CountAsync());
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Catalog_webhook_merges_delayed_events_and_daily_snapshot_by_place()
    {
        await using var pg = new PerformanceDatabase();
        await pg.InitializeAsync();
        await using var db = pg.Open();
        await YukuTripSyncTests.SeedAsync(db);
        await using var factory = new Factory(SigningKey, pg.ConnectionString, CatalogKey);
        using var client = factory.CreateClient();
        YukuCatalogBatch Event(int minute, params YukuCatalogItem[] items) =>
            Batch(minute) with { PerPlace = true, Items = items };
        var archive = Event(3) with { RemovedPlaceIds = [Food.GooglePlaceId] };
        Assert.False((await SendCatalog(client, archive)).Repeated);
        Assert.Equal(1, (await SendCatalog(client, Event(2, Food))).Superseded);
        Assert.Empty(db.Recommendations.IgnoreQueryFilters());
        var newer = Event(5, Hotel with { Name = "Renamed hotel" });
        var together = await Task.WhenAll(SendCatalog(client, newer), SendCatalog(client, newer));
        Assert.Single(together, r => r.Created == 1);
        Assert.Single(together, r => r.Repeated);
        var daily = await SendCatalog(client, Event(4, Food, Hotel));
        Assert.Equal(1, daily.Created);
        Assert.Equal(1, daily.Superseded);
        Assert.Equal("Renamed hotel", (await db.Recommendations.AsNoTracking().SingleAsync(r => r.Category == "Hotel")).Title);
        var id = (await db.Recommendations.AsNoTracking().SingleAsync(r => r.Category == "Food")).Id;
        await Reject(client, CatalogRequest(Event(5, Hotel)), HttpStatusCode.Conflict, "catalog_conflict");
        await Reject(client, CatalogRequest(Batch(6)), HttpStatusCode.Conflict, "catalog_conflict");
        var results = await Task.WhenAll(SendCatalog(client, Event(6, Food, Hotel)),
            SendCatalog(client, Event(7) with { RemovedPlaceIds = [Food.GooglePlaceId] }));
        Assert.Equal(1, results.Sum(r => r.Archived));
        Assert.Single(db.Recommendations);
        Assert.Equal(1, (await SendCatalog(client, Event(8, Food, Hotel))).Updated);
        Assert.Equal(id, (await db.Recommendations.AsNoTracking().SingleAsync(r => r.Category == "Food")).Id);
        Assert.Equal(2, await db.YukuCatalogPlaceVersions.CountAsync());
        Assert.False(await db.YukuCatalogPlaceVersions.AnyAsync(v => v.IsRemoved));
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Catalog_free_flag_alone_changes_access_without_moving_or_duplicating_a_pin()
    {
        await using var pg = new PerformanceDatabase();
        await pg.InitializeAsync();
        await using var db = pg.Open();
        await YukuTripSyncTests.SeedAsync(db);
        var destination = (await db.Destinations.SingleAsync()).Id;
        db.FreeMapCities.Add(new FreeMapCity { Id = Guid.NewGuid(), DestinationId = destination, CitySlug = "tokyo",
            IsEnabled = true, DisplayName = "Tokyo", CenterLatitude = Food.Lat, CenterLongitude = Food.Lng });
        await db.SaveChangesAsync();
        await using var factory = new Factory(SigningKey, pg.ConnectionString, CatalogKey);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var map = scope.ServiceProvider.GetRequiredService<FreeMapPreviewService>();
        YukuCatalogBatch Event(int minute, bool free) => Batch(minute) with { PerPlace = true, Items = [Food with { Free = free }] };
        await SendCatalog(client, Event(1, true));
        var open = Assert.Single((await map.GetCityAsync("tokyo"))!.Markers);
        var id = open.Recommendation!.Id;
        Assert.Equal(1, (await SendCatalog(client, Event(2, false))).Updated);
        var locked = Assert.Single((await map.GetCityAsync("tokyo"))!.Markers);
        Assert.Equal((Food.Lat, Food.Lng), (locked.Latitude, locked.Longitude));
        Assert.Null(locked.Recommendation);
        Assert.Equal(FreeMapMarkerAccess.Locked, locked.Access);
        Assert.NotEqual(open.MarkerKey, locked.MarkerKey);
        Assert.Empty(db.Recommendations.ForFreePreview());
        Assert.Equal(id, (await db.Recommendations.AsNoTracking().SingleAsync()).Id);
        await SendCatalog(client, Event(3, false) with { Items = [], RemovedPlaceIds = [Food.GooglePlaceId] });
        Assert.True((await db.YukuCatalogPlaceVersions.AsNoTracking().SingleAsync()).IsRemoved);
        Assert.Empty((await map.GetCityAsync("tokyo"))!.Markers);
        Assert.Equal(1, (await SendCatalog(client, Event(2, true))).Superseded);
        await SendCatalog(client, Event(4, true));
        Assert.Equal(id, Assert.Single((await map.GetCityAsync("tokyo"))!.Markers).Recommendation!.Id);
    }

    [Fact]
    public async Task Catalog_webhook_respects_last_legacy_sync_and_rejects_mixed_modes()
    {
        await using var factory = new Factory(catalogKey: CatalogKey);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await YukuTripSyncTests.SeedAsync(db);
        await SendCatalog(client, Batch(2));
        var stale = Batch(1) with { PerPlace = true, Items = [], RemovedPlaceIds = [Food.GooglePlaceId] };
        Assert.Equal(1, (await SendCatalog(client, stale)).Superseded);
        Assert.Equal(2, await db.Recommendations.CountAsync());
        await Reject(client, CatalogRequest(Batch(3) with { PerPlace = true, InitialOnly = true }),
            HttpStatusCode.UnprocessableEntity, "invalid_catalog");
        var latest = Batch(3) with { PerPlace = true, Items = [Hotel] };
        await SendCatalog(client, latest);
        await Reject(client, CatalogRequest(Batch(4)), HttpStatusCode.Conflict, "catalog_conflict");
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Catalog_orders_parallel_publishes_and_propagates_to_map_search_planner_and_sync()
    {
        await using var pg = new PerformanceDatabase();
        await pg.InitializeAsync();
        await using var db = pg.Open();
        Assert.False(db.Database.HasPendingModelChanges());
        await YukuTripSyncTests.SeedAsync(db);
        var destination = (await db.Destinations.SingleAsync()).Id;
        db.FreeMapCities.Add(new FreeMapCity { Id = Guid.NewGuid(), DestinationId = destination, CitySlug = "tokyo",
            IsEnabled = true, DisplayName = "Tokyo", CenterLatitude = Food.Lat, CenterLongitude = Food.Lng, FreeRadiusKm = 2 });
        await db.SaveChangesAsync();
        await using var factory = new Factory(SigningKey, pg.ConnectionString, CatalogKey);
        using var client = factory.CreateClient();
        var trip = await SendPublicationAsync(client, Envelope(YukuTripSyncTests.Sample()), HttpStatusCode.Created);
        var login = await client.PostAsJsonAsync("/api/auth/pin-login", new PinLoginRequestDto("195672"));
        login.EnsureSuccessStatusCode();
        var session = (await login.Content.ReadFromJsonAsync<AuthSessionDto>(Options))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        async Task<MobileSyncStateDto> State() =>
            (await client.GetFromJsonAsync<MobileSyncStateDto>("/api/mobile/sync-state", Options))!;
        async Task<MobileBootstrapDto> Bootstrap() =>
            (await client.GetFromJsonAsync<MobileBootstrapDto>("/api/mobile/bootstrap?destinationSlug=japon", Options))!;
        async Task<List<RecommendationDto>> Search(string query)
        {
            using var response = await client.PostAsJsonAsync("/api/mobile/places/search", new PlaceSearchRequest(query, City: "Tokyo"));
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<List<RecommendationDto>>(Options))!;
        }
        var initial = await State();
        var concurrent = await Task.WhenAll(SendCatalog(client, Batch()), SendCatalog(client, Batch()));
        Assert.Single(concurrent, x => x.Created == 2);
        Assert.Single(concurrent, x => x.Repeated);
        var added = await State();
        Assert.True(added.CatalogVersion > initial.CatalogVersion);
        Assert.True(added.FreeCatalogVersion > initial.FreeCatalogVersion);
        Assert.Equal(initial.ItineraryVersion, added.ItineraryVersion);
        Assert.False(added.Capabilities.CanEditItinerary);
        var food = Assert.Single(await Search("ramen"));
        Assert.Equal(Food.GooglePlaceId, food.ProviderPlaceId);
        Assert.Equal("Hotel", (await Search("Sakura Inn")).First().Category);
        Assert.Equal(2, (await Bootstrap()).Recommendations.Count);
        using var scope = factory.Services.CreateScope();
        var planner = scope.ServiceProvider.GetRequiredService<TravelRecommendationPlanningService>();
        var user = await db.AppUsers.SingleAsync();
        var map = scope.ServiceProvider.GetRequiredService<FreeMapPreviewService>();
        Assert.Contains((await map.GetCityAsync("tokyo"))!.Markers, m => m.Recommendation?.Id == food.Id);
        Assert.Contains(await planner.LoadUnlockedRecommendationsAsync(user, [destination], "Tokyo", default), r => r.Id == food.Id);

        var visit = await db.Reservations.FirstAsync(r => r.Title == "Jardín");
        visit.RecommendationId = food.Id;
        visit.PlanningKind = ScheduleItemKind.Recommendation;
        visit.TimePrecision = ItineraryTimePrecision.PeriodOnly;
        db.RecommendationInteractionSignals.Add(new RecommendationInteractionSignal
        {
            Id = Guid.NewGuid(), TripId = trip.TripId, UserId = user.Id, RecommendationId = food.Id,
            Signal = RecommendationSignal.Saved, CreatedAtUtc = DateTimeOffset.UtcNow, OccurredAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        var reservations = await db.Reservations.CountAsync();
        Assert.Equal(0, (await SendCatalog(client, Batch(1) with { Items = [Hotel, Food] })).Updated);
        Assert.Equal(added.CatalogVersion, (await State()).CatalogVersion);
        foreach (var stale in new[] { Batch(), Batch(1) with { Items = [Hotel] }, Batch(2) with { InitialOnly = true } })
            await Reject(client, CatalogRequest(stale), HttpStatusCode.Conflict, "catalog_conflict");
        var changed = await SendCatalog(client, Batch(2) with { Items = [Food with { Name = "Yuzu ramen" }] });
        Assert.Equal(1, changed.Updated);
        Assert.Equal(food.Id, Assert.Single(await Search("yuzu")).Id);
        Assert.Single(await Search("Sakura Inn"));
        var edited = await State();
        Assert.True(edited.CatalogVersion > added.CatalogVersion);
        var removed = await SendCatalog(client, Batch(3) with { Items = [], RemovedPlaceIds = [Food.GooglePlaceId] });
        Assert.Equal(1, removed.Archived);
        Assert.True((await State()).CatalogVersion > edited.CatalogVersion);
        Assert.DoesNotContain((await Bootstrap()).Recommendations, r => r.Id == food.Id);
        var discover = await client.GetFromJsonAsync<MobileDiscoverDto>("/api/mobile/discover?destinationSlug=japon", Options);
        Assert.Equal(Hotel.GooglePlaceId, Assert.Single(discover!.Recommendations).ProviderPlaceId);
        Assert.Empty(await Search("yuzu"));
        Assert.DoesNotContain((await map.GetCityAsync("tokyo"))!.Markers, m => m.Recommendation?.Id == food.Id);
        Assert.DoesNotContain(await planner.LoadUnlockedRecommendationsAsync(user, [destination], "Tokyo", default), r => r.Id == food.Id);
        var today = await client.GetFromJsonAsync<TodayDto>($"/api/mobile/today?date={visit.Date:yyyy-MM-dd}", Options);
        Assert.Contains(today!.Sections.SelectMany(s => s.Reservations), r => r.Id == visit.Id);
        Assert.Equal(reservations, await db.Reservations.CountAsync());
        Assert.Equal(food.Id, (await db.Reservations.AsNoTracking().SingleAsync(r => r.Id == visit.Id)).RecommendationId);
        Assert.True(await db.RecommendationInteractionSignals.AnyAsync(s => s.RecommendationId == food.Id && s.Signal == RecommendationSignal.Saved));
        Assert.Equal(1, (await SendCatalog(client, Batch(4))).Updated);
        Assert.Equal(food.Id, Assert.Single(await Search("ramen")).Id);
        Assert.Equal(2, await db.Recommendations.IgnoreQueryFilters().CountAsync());
        Assert.Equal(initial.ItineraryVersion, (await State()).ItineraryVersion);
    }
}
