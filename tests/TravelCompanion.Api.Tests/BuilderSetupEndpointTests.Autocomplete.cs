using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class BuilderSetupEndpointTests
{
    private const string AutocompletePath = "/api/mobile/places/autocomplete";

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
        Assert.Empty(factory.GooglePlaces.AutocompleteCalls);
        Assert.Equal(0, factory.GooglePlaces.SearchCount);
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
