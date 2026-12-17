using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_Separate_places_database_changes_are_visible_without_sync_and_saved_travel_survives_withdrawal()
    {
        await using var travel = new PerformanceDatabase();
        await travel.InitializeAsync();
        var options = new NpgsqlConnectionStringBuilder(travel.ConnectionString)
        {
            Pooling = false, SearchPath = "public", Options = null, CommandTimeout = 120
        };
        // PerformanceDatabase rejects non-loopback hosts. Never create objects in a shared public schema.
        await using var admin = new NpgsqlConnection(options.ConnectionString);
        await admin.OpenAsync();
        var name = $"places_{Guid.NewGuid():N}";
        await using (var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin))
            await create.ExecuteNonQueryAsync();
        try
        {
            options.Database = name;
            await using var places = new NpgsqlConnection(options.ConnectionString);
            await places.OpenAsync();
            async Task EditAsync(string sql)
            {
                await using var cmd = new NpgsqlCommand(sql, places);
                await cmd.ExecuteNonQueryAsync();
            }

            await EditAsync("""
                CREATE TABLE public.yj_lugares (
                    place_id text PRIMARY KEY, en_app boolean, free boolean, nombre text, ciudad text DEFAULT 'Tokyo',
                    tipo text DEFAULT 'Ramen', tipo_en text, kind text DEFAULT 'restaurant', lat numeric, lng numeric,
                    comentario text DEFAULT 'Comentario', comentario_en text DEFAULT 'Comment', extra text, extra_en text,
                    reserva text, reserva_en text, precio text, tabelog numeric, confianza int, grupo text);
                INSERT INTO public.yj_lugares(place_id,en_app,free,nombre,lat,lng) VALUES
                    ('ChIJhidden',false,true,'Ramen oculto',35.7,139.7),
                    ('ChIJnever',false,false,'Ramen privado',35.6,139.6),
                    ('ChIJlocked',true,false,'Ramen exclusivo',35.681236,139.767125),
                    ('ChIJopen',true,true,'Ramen abierto',35.84,139.82);
                """);
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:YukuPlaces"] = options.ConnectionString
            }).Build();
            await using var factory = new TrialApiFactory(travel.ConnectionString);
            await factory.SeedAsync();
            using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.AddSingleton(_ => new PlaceDataSource(config));
                services.AddScoped<IPlaceSource, SupabasePlaceSource>();
                services.AddSingleton<IGooglePlacesService>(new CatalogGoogleResults());
            }));
            using var client = app.CreateClient();
            var tripId = await PrepareTripAsync(client, "direct-catalog");
            var placeId = PlaceSelection.IdFor("ChIJopen");
            var lockedId = PlaceSelection.IdFor("ChIJlocked");
            async Task<MobileSyncStateDto> StateAsync() =>
                (await client.GetFromJsonAsync<MobileSyncStateDto>("/api/mobile/sync-state", JsonOptions))!;
            async Task<List<RecommendationDto>> SearchAsync()
            {
                using var result = await client.PostAsJsonAsync("/api/mobile/places/search", new PlaceSearchRequest("ramen"));
                result.EnsureSuccessStatusCode();
                return (await result.Content.ReadFromJsonAsync<List<RecommendationDto>>(JsonOptions))!;
            }

            var before = await StateAsync();
            Assert.True(before.CatalogAvailable);
            var mapJson = await client.GetStringAsync("/api/mobile/free-map/tokyo");
            Assert.DoesNotContain("exclusivo", mapJson);
            Assert.DoesNotContain("ChIJlocked", mapJson);
            Assert.DoesNotContain(lockedId.ToString(), mapJson);
            var map = System.Text.Json.JsonSerializer.Deserialize<FreeMapPreviewDto>(mapJson, JsonOptions)!;
            Assert.Equal(2, map.Markers.Count);
            var locked = Assert.Single(map.Markers, m => m.Access == FreeMapMarkerAccess.Locked);
            Assert.Null(locked.Recommendation);
            Assert.Equal(35.681236m, locked.Latitude);
            Assert.Equal(139.767125m, locked.Longitude);
            Assert.Equal(placeId, Assert.Single(map.Markers, m => m.Access == FreeMapMarkerAccess.Unlocked).Recommendation!.Id);
            Assert.Equal(placeId, Assert.Single(await SearchAsync()).Id);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/mobile/recommendations/{lockedId}")).StatusCode);
            var google = await client.PostAsJsonAsync("/api/mobile/places/autocomplete",
                new PlaceAutocompleteRequest("match", "Tokyo", Guid.NewGuid().ToString()));
            Assert.Equal("ChIJother", Assert.Single((await google.Content.ReadFromJsonAsync<List<PlaceSuggestionDto>>())!).PlaceId);

            var favoriteUrl = $"/api/mobile/recommendations/{placeId}/favorite";
            var detailUrl = $"/api/mobile/recommendations/{placeId}";
            Assert.Equal(HttpStatusCode.NotFound,
                (await client.PutAsync($"/api/mobile/recommendations/{lockedId}/favorite", null)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync(favoriteUrl, null)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync(favoriteUrl, null)).StatusCode);
            using (var other = app.CreateClient())
            {
                var otherLogin = await LoginAsync(other, "another-account");
                other.DefaultRequestHeaders.Authorization = new("Bearer", otherLogin.Token);
                Assert.False((await other.GetFromJsonAsync<RecommendationDto>(detailUrl, JsonOptions))!.IsFavorite);
                Assert.Equal(HttpStatusCode.NoContent, (await other.DeleteAsync(favoriteUrl)).StatusCode);
            }
            await EditAsync("UPDATE public.yj_lugares SET nombre='Ramen nuevo' WHERE place_id='ChIJopen'");
            var renamed = Assert.Single(await SearchAsync());
            Assert.Equal(placeId, renamed.Id);
            Assert.Equal("Ramen nuevo", renamed.Title);
            Assert.True((await client.GetFromJsonAsync<RecommendationDto>(detailUrl, JsonOptions))!.IsFavorite);
            var after = await StateAsync();
            Assert.NotEqual(before.CatalogVersion, after.CatalogVersion);
            Assert.NotEqual(before.FreeCatalogVersion, after.FreeCatalogVersion);
            Assert.Equal(after.CatalogVersion, (await StateAsync()).CatalogVersion);
            using var save = await client.PostAsJsonAsync("/api/ai/save-itinerary-item",
                new SaveItineraryItemRequest(placeId, new(2026, 11, 1), new(12, 0), null, Guid.NewGuid()), JsonOptions);
            save.EnsureSuccessStatusCode();
            Assert.True((await save.Content.ReadFromJsonAsync<SaveItineraryItemResponse>(JsonOptions))!.Saved);

            await EditAsync("UPDATE public.yj_lugares SET free=false WHERE place_id='ChIJopen'");
            Assert.Empty(await SearchAsync());
            Assert.NotEqual(after.FreeCatalogVersion, (await StateAsync()).FreeCatalogVersion);
            await EditAsync("UPDATE public.yj_lugares SET en_app=false, free=true WHERE place_id='ChIJopen'");
            Assert.Single((await client.GetFromJsonAsync<FreeMapPreviewDto>("/api/mobile/free-map/tokyo", JsonOptions))!.Markers);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/mobile/recommendations/{placeId}")).StatusCode);
            await EditAsync("ALTER TABLE public.yj_lugares RENAME TO unavailable");
            var unavailable = await StateAsync();
            Assert.False(unavailable.CatalogAvailable);
            Assert.Equal(tripId, unavailable.TripId);
            var failed = await client.GetAsync("/api/mobile/free-map/tokyo");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
            var error = await failed.Content.ReadAsStringAsync();
            Assert.Contains("catalog_unavailable", error);
            Assert.DoesNotContain(name, error);
            Assert.Contains("Ramen nuevo", await client.GetStringAsync("/api/mobile/today?date=2026-11-01"));
            var bootstrap = await client.GetFromJsonAsync<MobileBootstrapDto>("/api/mobile/bootstrap", JsonOptions);
            Assert.False(bootstrap!.CatalogAvailable);
            Assert.Empty(bootstrap.Recommendations);
            Assert.Equal(placeId, Assert.Single(bootstrap.Schedule!.Items).RecommendationId);
            var setup = await client.GetFromJsonAsync<BuilderTripSetupDto>("/api/mobile/builder/setup", JsonOptions);
            var saved = Assert.Single(setup!.Schedule!.Items);
            Assert.Equal(placeId, saved.RecommendationId);
            Assert.Equal("Ramen nuevo", saved.Title);
            Assert.Equal(35.84m, saved.Latitude);
            await using var db = travel.Open();
            Assert.Equal(placeId, (await db.FavoritePlaces.SingleAsync()).RecommendationId);
            Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(favoriteUrl)).StatusCode);
            Assert.Empty(await db.FavoritePlaces.AsNoTracking().ToListAsync());
            Assert.Null(db.Model.FindEntityType(typeof(TravelCompanion.Api.Models.Recommendation)));
            Assert.Equal("ChIJopen", (await db.Reservations.SingleAsync()).ProviderPlaceId);
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE {name}", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task Paid_catalog_includes_locked_places_but_excludes_unpublished_places()
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddScoped<IPlaceSource>(_ => new SyntheticPlaces(
                new YukuCatalogItem("ChIJlocked", "Hotel Kyoto", "Kyoto", "hotel", 35.01m, 135.76m,
                    Note: "Nota en español", NoteEn: "English note")))));
        using var client = app.CreateClient();
        var login = await LoginAsync(client, "paid-direct");
        client.DefaultRequestHeaders.Authorization = new("Bearer", login.Token);
        var arrival = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10);
        var setup = await client.PutAsJsonAsync("/api/mobile/builder/setup", new SaveBuilderTripSetupRequest(
            arrival, arrival.AddDays(4), "Asia/Tokyo", 0,
            [new BuilderTripSetupSegmentDto("Kyoto", arrival, arrival.AddDays(4))]), JsonOptions);
        setup.EnsureSuccessStatusCode();
        var unlock = await client.PostAsJsonAsync("/api/mobile/pass/redeem", new RedeemTravelPassRequest("4321"), JsonOptions);
        unlock.EnsureSuccessStatusCode();
        var session = await unlock.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new("Bearer", session!.Token);
        var discover = await client.GetFromJsonAsync<MobileDiscoverDto>("/api/mobile/discover", JsonOptions);
        var place = Assert.Single(discover!.Recommendations);
        Assert.Equal("Hotel", place.Category);
        Assert.Equal(PlaceSelection.IdFor("ChIJlocked"), place.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/mobile/recommendations/{PlaceSelection.IdFor("ChIJhidden")}")).StatusCode);
        using var scope = app.Services.CreateScope();
        var catalog = await PlaceCatalog.ReadAsync(scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>(),
            scope.ServiceProvider.GetRequiredService<IPlaceSource>(), default);
        Assert.Equal("English note", RecommendationPresentation.ToDto(Assert.Single(catalog.Places), locale: "en").Description);
        Assert.Equal("Nota en español", RecommendationPresentation.ToDto(Assert.Single(catalog.Places), locale: "es").Description);
    }
}
