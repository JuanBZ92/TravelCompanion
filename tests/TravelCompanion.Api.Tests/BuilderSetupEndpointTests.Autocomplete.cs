using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class BuilderSetupEndpointTests
{
    private const string AutocompletePath = "/api/mobile/places/autocomplete";

    [Fact]
    public async Task Unavailable_catalog_never_falls_through_to_any_search_provider()
    {
        await using var factory = new BuilderApiFactory(new UnavailableCatalog());
        var token = await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var session = Guid.NewGuid().ToString();
        async Task UnavailableAsync<T>(string path, T request)
        {
            using var response = await client.PostAsJsonAsync(path, request, JourneyJson);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Contains("catalog_unavailable", await response.Content.ReadAsStringAsync());
        }

        await UnavailableAsync("/api/mobile/places/search-page", new PlaceSearchRequest("Museum", IncludeGoogle: true));
        await UnavailableAsync(AutocompletePath, new PlaceAutocompleteRequest("Museum", "Tokyo", session,
            Mode: PlaceAutocompleteMode.Place) { AllJapan = true, GoogleOnly = true });
        foreach (var mode in new[] { PlaceAutocompleteMode.Place, PlaceAutocompleteMode.Hotel })
            await UnavailableAsync(AutocompletePath, new PlaceAutocompleteRequest("Museum", "Tokyo", session,
                "en", mode, ["Tokyo", "Kyoto"]));
        await UnavailableAsync("/api/mobile/places/details", new PlaceDetailsRequest("external", session));
        Assert.Empty(factory.GooglePlaces.AutocompleteCalls);
        Assert.Empty(factory.GooglePlaces.DetailsCalls);
        Assert.Equal(0, factory.GooglePlaces.SearchCount);
    }

    private sealed class UnavailableCatalog : IPlaceSource
    {
        public Task<PlaceSelection> ReadAsync(CancellationToken ct) => throw new PlaceSourceUnavailableException();
    }

    [Theory]
    [InlineData(PlaceAutocompleteMode.Place)]
    [InlineData(PlaceAutocompleteMode.Hotel)]
    public async Task Autocomplete_checks_every_authorized_city_before_contacting_google(PlaceAutocompleteMode mode)
    {
        await using var factory = new BuilderApiFactory();
        var token = await factory.SeedBuilderAsync();
        var id = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
            var destination = await db.Destinations.SingleAsync();
            db.Recommendations.Add(new Recommendation
            {
                Id = id, DestinationId = destination.Id, Title = "Sakura QA",
                Category = "Hotel", Neighborhood = "Tokyo, Japan", Description = "Synthetic",
                Latitude = 35, Longitude = 139, PriceLevel = "low", ProviderPlaceId = "synthetic-id"
            });
            await db.SaveChangesAsync();
        }

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var request = new PlaceAutocompleteRequest("sakúra", "Kyoto", Guid.NewGuid().ToString(),
            "es-ES", mode, ["Kyoto", "Tokyo", "Osaka"]);
        using var response = await client.PostAsJsonAsync(AutocompletePath, request, JourneyJson);
        response.EnsureSuccessStatusCode();
        var result = Assert.Single((await response.Content.ReadFromJsonAsync<List<PlaceSuggestionDto>>())!);
        Assert.Equal("Tokyo", result.City);
        Assert.Equal("YUKU", result.Provider);
        Assert.Equal(id, result.RecommendationId);
        Assert.Equal($"yuku:{id:N}", result.PlaceId);
        Assert.Equal(35m, result.Latitude);
        using var details = await client.PostAsJsonAsync("/api/mobile/places/details",
            new PlaceDetailsRequest(result.PlaceId, request.SessionToken));
        Assert.Equal(HttpStatusCode.BadRequest, details.StatusCode);
        Assert.Empty(factory.GooglePlaces.DetailsCalls);
        Assert.Empty(factory.GooglePlaces.AutocompleteCalls);
        Assert.Equal(0, factory.GooglePlaces.SearchCount);
    }

    [Fact]
    public async Task National_activity_search_does_not_limit_places_to_trip_cities_and_allows_explicit_google_search()
    {
        await using var factory = new BuilderApiFactory();
        var token = await factory.SeedBuilderAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
            var destination = await db.Destinations.SingleAsync();
            foreach (var city in new[] { "Osaka", "Kyoto" })
                db.Recommendations.Add(new Recommendation
                {
                    Id = Guid.NewGuid(), DestinationId = destination.Id, Title = "Sakura " + city,
                    Category = "Museum", Neighborhood = city + ", Japan", Description = "Synthetic",
                    Latitude = 35, Longitude = 139, PriceLevel = "low"
                });
            await db.SaveChangesAsync();
        }
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var request = new PlaceAutocompleteRequest("Sakura", "Kioto", Guid.NewGuid().ToString(),
            "es", PlaceAutocompleteMode.Place) { AllJapan = true };
        using var local = await client.PostAsJsonAsync(AutocompletePath, request, JourneyJson);
        local.EnsureSuccessStatusCode();
        var results = await local.Content.ReadFromJsonAsync<List<PlaceSuggestionDto>>();
        Assert.Equal(["Kyoto", "Osaka"], results!.Select(place => place.City));
        Assert.Empty(factory.GooglePlaces.AutocompleteCalls);
        using var external = await client.PostAsJsonAsync(AutocompletePath, request with { GoogleOnly = true }, JourneyJson);
        external.EnsureSuccessStatusCode();
        using var automatic = await client.PostAsJsonAsync(AutocompletePath, request with { Query = "Unlisted" }, JourneyJson);
        automatic.EnsureSuccessStatusCode();
        Assert.Equal(2, factory.GooglePlaces.AutocompleteCalls.Count);
        Assert.All(factory.GooglePlaces.AutocompleteCalls, call => { Assert.Null(call.City); Assert.Null(call.Cities); });
    }

    [Fact]
    public async Task Autocomplete_bounds_external_requests_preserves_city_and_accepts_legacy_hotel_clients()
    {
        await using var factory = new BuilderApiFactory();
        var token = await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var session = Guid.NewGuid().ToString();
        var request = new PlaceAutocompleteRequest("unlisted", "Tokyo", session, "en-US",
            PlaceAutocompleteMode.Place, [" Tokyo ", "tokyo", "Osaka", "Kyoto"]);
        using var response = await client.PostAsJsonAsync(AutocompletePath, request, JourneyJson);
        response.EnsureSuccessStatusCode();
        var results = await response.Content.ReadFromJsonAsync<List<PlaceSuggestionDto>>();
        Assert.NotNull(results);
        Assert.Equal(["Tokyo", "Kyoto"], factory.GooglePlaces.AutocompleteCalls.Select(item => item.City));
        Assert.All(factory.GooglePlaces.AutocompleteCalls, item =>
        {
            Assert.Equal(session, item.SessionToken);
            Assert.Equal("en-US", item.Locale);
            Assert.Equal(PlaceAutocompleteMode.Place, item.Mode);
            Assert.Null(item.Cities);
        });
        Assert.Equal("Tokyo", Assert.Single(results, item => item.PlaceId == "same").City);
        Assert.Equal("Kyoto", Assert.Single(results, item => item.PlaceId == "only-Kyoto").City);
        Assert.All(results, item => Assert.Equal("Google", item.Provider));

        using var legacy = await client.PostAsJsonAsync(AutocompletePath, new { query = "Kamo QA", city = "Kyoto", sessionToken = session });
        legacy.EnsureSuccessStatusCode();
        Assert.Equal(3, factory.GooglePlaces.AutocompleteCalls.Count);
        Assert.Equal(new PlaceAutocompleteRequest("Kamo QA", "Kyoto", session), factory.GooglePlaces.AutocompleteCalls.Last());
    }

    [Fact]
    public async Task Autocomplete_fetches_only_the_selected_place_and_preserves_its_city_and_source()
    {
        await using var factory = new BuilderApiFactory();
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        var owner = await LoginPaidAsync(client);
        var setup = await CreateJapanTripAsync(client);
        var session = Guid.NewGuid().ToString();
        using var suggestions = await client.PostAsJsonAsync(AutocompletePath,
            new PlaceAutocompleteRequest("New place", "Tokyo", session, "en", PlaceAutocompleteMode.Place, ["Tokyo", "Kyoto"]),
            JourneyJson);
        suggestions.EnsureSuccessStatusCode();
        var selection = Assert.Single((await suggestions.Content.ReadFromJsonAsync<List<PlaceSuggestionDto>>())!,
            item => item.City == "Kyoto");
        Assert.Empty(factory.GooglePlaces.DetailsCalls);
        var request = new PlaceDetailsRequest(selection.PlaceId, session, "en");
        using var details = await client.PostAsJsonAsync("/api/mobile/places/details", request);
        details.EnsureSuccessStatusCode();
        var place = (await details.Content.ReadFromJsonAsync<RecommendationDto>(JourneyJson))!;
        Assert.Equal(request, Assert.Single(factory.GooglePlaces.DetailsCalls));
        var saved = await AddPlanAsync(client, new(null, place.ProviderPlaceId, place.Title, Transfer, "afternoon",
            false, null, null, selection.City, null, place.Neighborhood, null, place.Latitude, place.Longitude,
            setup.Revision, Guid.NewGuid().ToString("N")));
        using var fresh = factory.CreateClient();
        Assert.Equal(owner.UserId, (await LoginPaidAsync(fresh)).UserId);
        var schedule = await fresh.GetFromJsonAsync<TripScheduleDto>("/api/me/schedule", JourneyJson);
        var item = Assert.Single(schedule!.Items, x => x.Type != ReservationType.Lodging);
        Assert.Equal(saved.Item!.Id, item.Id);
        Assert.Equal("Kyoto", item.City);
        Assert.Equal(ItineraryItemSource.GooglePlace, item.ItemSource);
        Assert.Equal(selection.PlaceId, item.ProviderPlaceId);
        Assert.Single(factory.GooglePlaces.DetailsCalls);
    }

    [Fact]
    public async Task Place_search_rejects_oversized_input_before_contacting_the_provider()
    {
        await using var factory = new BuilderApiFactory();
        var token = await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        foreach (var request in new[] { new PlaceSearchRequest(new string('a', 201), IncludeGoogle: true),
                     new PlaceSearchRequest("Museum", City: new string('b', 121), IncludeGoogle: true) })
        {
            using var response = await client.PostAsJsonAsync("/api/mobile/places/search", request, JourneyJson);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        Assert.Equal(0, factory.GooglePlaces.SearchCount);
    }

    [Fact]
    public async Task Autocomplete_rejects_malformed_scopes_and_revoked_pass_before_google()
    {
        await using var factory = new BuilderApiFactory();
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        await LoginPaidAsync(client);
        await CreateJapanTripAsync(client);
        var request = new PlaceAutocompleteRequest("unlisted", "Tokyo", Guid.NewGuid().ToString(),
            "en-US", PlaceAutocompleteMode.Place, ["Tokyo", "Kyoto"]);
        foreach (var invalid in new[] { request with { Cities = ["Tokyo", " "] },
                     request with { Cities = Enumerable.Repeat("Tokyo", PlaceAutocompleteRequest.MaxCities + 1).ToList() } })
        {
            using var response = await client.PostAsJsonAsync(AutocompletePath, invalid, JourneyJson);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        (await db.BuilderAccessGrants.SingleAsync()).RevokedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        using var denied = await client.PostAsJsonAsync(AutocompletePath, request, JourneyJson);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Empty(factory.GooglePlaces.AutocompleteCalls);
    }
}
