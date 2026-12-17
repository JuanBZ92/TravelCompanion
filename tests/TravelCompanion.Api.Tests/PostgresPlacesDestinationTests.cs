using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TravelCompanion.Api.Controllers;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using Xunit.Abstractions;

namespace TravelCompanion.Api.Tests;

public sealed class PostgresPlacesDestinationTests(ITestOutputHelper output)
{
    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Search_and_details_use_the_session_trip_or_latest_valid_grant_without_extra_queries()
    {
        await using var fixture = new PerformanceDatabase();
        await fixture.InitializeAsync();
        await using var db = fixture.Open();
        var user = new AppUser { Id = Guid.NewGuid(), Email = "places@example.test", DisplayName = "Test" };
        var other = new AppUser { Id = Guid.NewGuid(), Email = "other@example.test", DisplayName = "Other" };
        var tripDestination = DestinationFor("trip");
        var grantDestination = DestinationFor("grant");
        var fallback = DestinationFor("japon");
        var trip = new Trip
        {
            Id = Guid.NewGuid(), AppUserId = user.Id, DestinationId = tripDestination.Id,
            TravelerName = "Test", StartsOn = new(2030, 1, 1), EndsOn = new(2030, 1, 4)
        };
        var now = DateTimeOffset.UtcNow;
        BuilderAccessGrant Grant(int daysAgo) => new()
        {
            Id = Guid.NewGuid(), AppUserId = user.Id, DestinationId = fallback.Id,
            CreatedAtUtc = now.AddDays(-daysAgo), Status = BuilderAccessStatus.Active
        };
        var latestValid = Grant(5);
        latestValid.DestinationId = grantDestination.Id;
        var expired = Grant(4);
        expired.ExpiresAtUtc = now.AddDays(-1);
        var revoked = Grant(3);
        revoked.RevokedAtUtc = now.AddDays(-1);
        var pending = Grant(2);
        pending.Status = BuilderAccessStatus.PurchasePending;
        var foreign = Grant(1);
        foreign.AppUserId = other.Id;
        db.AddRange(user, other, tripDestination, grantDestination, fallback, trip,
            Grant(6), latestValid, expired, revoked, pending, foreign);
        await db.SaveChangesAsync();
        var sessions = new UserSessionService(db);
        var (_, tripToken) = await sessions.CreateSessionAsync(user, tripId: trip.Id);
        var (_, builderToken) = await sessions.CreateSessionAsync(user, accessMode: SessionAccessMode.Builder);
        db.ChangeTracker.Clear();

        // Session + destination, plus grant validation for Builder and catalog lookup for Search.
        await CheckAsync(tripToken, tripDestination.Id, searchSelects: 3, detailsSelects: 2);
        await CheckAsync(builderToken, grantDestination.Id, searchSelects: 4, detailsSelects: 3);

        async Task CheckAsync(string token, Guid expected, int searchSelects, int detailsSelects)
        {
            PlacesController NewRequest()
            {
                var http = new DefaultHttpContext();
                http.Request.Headers.Authorization = "Bearer " + token;
                fixture.Counter.Reset();
                return new PlacesController(db, new TravelerAccessService(sessions), new EchoPlaces(), new SyntheticPlaces())
                {
                    ControllerContext = new ControllerContext { HttpContext = http }
                };
            }

            var search = await NewRequest().Search(new PlaceSearchRequest("match", IncludeGoogle: true), default);
            var matches = Assert.IsAssignableFrom<IReadOnlyList<RecommendationDto>>(Assert.IsType<OkObjectResult>(search.Result).Value);
            Assert.Equal(expected, Assert.Single(matches).DestinationId);
            var searchCount = CountSelects();

            var details = await NewRequest().Details(new PlaceDetailsRequest("synthetic", Guid.NewGuid().ToString()), default);
            Assert.Equal(expected, Assert.IsType<RecommendationDto>(Assert.IsType<OkObjectResult>(details.Result).Value).DestinationId);
            var detailsCount = CountSelects();
            output.WriteLine($"{(expected == tripDestination.Id ? "Trip" : "Builder")} SELECTs: Search={searchCount}, Details={detailsCount}");
            Assert.Equal(searchSelects, searchCount);
            Assert.Equal(detailsSelects, detailsCount);
        }

        int CountSelects() => fixture.Counter.Commands.Count(sql =>
            sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase));
    }

    private static Destination DestinationFor(string slug) => new()
    {
        Id = Guid.NewGuid(), Name = slug, Slug = slug, Country = "Test", HeroImageUrl = "", ShortDescription = ""
    };

    private sealed class EchoPlaces : IGooglePlacesService
    {
        public Task<IReadOnlyList<RecommendationDto>> SearchAsync(Guid destinationId, PlaceSearchRequest request, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<RecommendationDto>>([Result(destinationId, "synthetic")]);

        public Task<RecommendationDto?> DetailsAsync(Guid destinationId, PlaceDetailsRequest request, CancellationToken ct) =>
            Task.FromResult<RecommendationDto?>(Result(destinationId, request.PlaceId));

        private static RecommendationDto Result(Guid destinationId, string placeId) =>
            new(Guid.Empty, destinationId, "Match", "Test", "Test", "Synthetic", [], "unknown",
                0m, 0m, 60, null, null, ContentAccessLevel.Free, [], null) { Provider = "Google", ProviderPlaceId = placeId };
    }
}
