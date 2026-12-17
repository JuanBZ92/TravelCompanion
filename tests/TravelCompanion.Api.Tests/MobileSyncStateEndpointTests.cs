using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed class MobileSyncStateEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task Sync_state_returns_small_independent_versions_and_honors_etag()
    {
        await using var factory = new SyncApiFactory();
        var seed = await factory.SeedAsync();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", seed.Token);

        using var first = await client.GetAsync("/api/mobile/sync-state");
        first.EnsureSuccessStatusCode();
        Assert.NotNull(first.Headers.ETag);
        var state = await first.Content.ReadFromJsonAsync<MobileSyncStateDto>(JsonOptions);
        Assert.NotNull(state);
        Assert.Equal(seed.TripId, state.TripId);
        Assert.Equal(7, state.ItineraryVersion);
        Assert.Equal(4, state.CatalogVersion);
        Assert.Equal(3, state.DocumentsVersion);
        Assert.False(state.Capabilities.CanEditItinerary);
        Assert.True(state.Capabilities.CanCalculateRoutes);

        // The previous validator for this exact fixture must force one full refresh.
        var oldTag = new EntityTagHeaderValue(
            $"\"m2-True-{state.TripId:N}-{state.DestinationId:N}-4-7-3-2-1-True-True-False-True-False-True-{state.AccessExpiresAtUtc.UtcTicks}\"");
        using var legacy = new HttpRequestMessage(HttpMethod.Get, "/api/mobile/sync-state");
        legacy.Headers.IfNoneMatch.Add(oldTag);
        using var refreshed = await client.SendAsync(legacy);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.NotEqual(oldTag, refreshed.Headers.ETag);
        Assert.Equal(first.Headers.ETag, refreshed.Headers.ETag);
        Assert.Equal(state, await refreshed.Content.ReadFromJsonAsync<MobileSyncStateDto>(JsonOptions));

        using var secondRequest = new HttpRequestMessage(HttpMethod.Get, "/api/mobile/sync-state");
        secondRequest.Headers.IfNoneMatch.Add(first.Headers.ETag);
        using var second = await client.SendAsync(secondRequest);
        Assert.Equal(HttpStatusCode.NotModified, second.StatusCode);
        Assert.Equal(0, second.Content.Headers.ContentLength ?? 0);
    }

    [Theory]
    [InlineData(nameof(MobileSyncStateDto.DestinationSlug))]
    [InlineData(nameof(MobileSyncStateDto.CatalogVersion))]
    [InlineData(nameof(TrialAccessStatusDto.FreePolicy))]
    [InlineData(nameof(TrialAccessStatusDto.PassPrice))]
    [InlineData(nameof(TrialAccessStatusDto.Currency))]
    [InlineData(nameof(TrialAccessStatusDto.AssistantRequestsRemaining))]
    public async Task Sync_state_refreshes_when_only_one_field_changes(string field)
    {
        await using var factory = new SyncApiFactory();
        var seed = await factory.SeedAsync(free: true);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", seed.Token);
        using var first = await client.GetAsync("/api/mobile/sync-state");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.NotNull(first.Headers.ETag);
        var state = await first.Content.ReadFromJsonAsync<MobileSyncStateDto>(JsonOptions);
        Assert.NotNull(state);
        var trial = Assert.IsType<TrialAccessStatusDto>(state.TrialAccess);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<FreePreviewOptions>>().Value;
        var expected = state;
        switch (field)
        {
            case nameof(MobileSyncStateDto.DestinationSlug):
                (await db.Destinations.SingleAsync()).Slug = "japan-renamed";
                expected = state with { DestinationSlug = "japan-renamed" };
                break;
            case nameof(MobileSyncStateDto.CatalogVersion):
                var key = MobileDataVersionScopes.Catalog(state.DestinationId!.Value);
                (await db.MobileDataVersions.SingleAsync(item => item.Scope == key)).Version++;
                expected = state with { CatalogVersion = state.CatalogVersion + 1 };
                break;
            case nameof(TrialAccessStatusDto.FreePolicy):
                (await db.BuilderAccessGrants.SingleAsync()).FreePolicy = FreeAccessPolicy.PersistentFree;
                expected = state with { TrialAccess = trial with { FreePolicy = FreeAccessPolicy.PersistentFree } };
                break;
            case nameof(TrialAccessStatusDto.PassPrice):
                options.PassPrice += 1m;
                expected = state with { TrialAccess = trial with { PassPrice = options.PassPrice } };
                break;
            case nameof(TrialAccessStatusDto.Currency):
                options.Currency = trial.Currency == "USD" ? "EUR" : "USD";
                expected = state with { TrialAccess = trial with { Currency = options.Currency } };
                break;
            case nameof(TrialAccessStatusDto.AssistantRequestsRemaining):
                (await db.BuilderAccessGrants.SingleAsync()).TrialAssistantRequestsUsed++;
                expected = state with { TrialAccess = trial with { AssistantRequestsRemaining = trial.AssistantRequestsRemaining - 1 } };
                break;
        }
        await db.SaveChangesAsync();

        client.DefaultRequestHeaders.IfNoneMatch.Add(first.Headers.ETag);
        using var changed = await client.GetAsync("/api/mobile/sync-state");
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.NotNull(changed.Headers.ETag);
        Assert.NotEqual(first.Headers.ETag, changed.Headers.ETag);
        Assert.Equal(expected, await changed.Content.ReadFromJsonAsync<MobileSyncStateDto>(JsonOptions));

        client.DefaultRequestHeaders.IfNoneMatch.Clear();
        using var unconditional = await client.GetAsync("/api/mobile/sync-state");
        Assert.Equal(HttpStatusCode.OK, unconditional.StatusCode);
        Assert.Equal(changed.Headers.ETag, unconditional.Headers.ETag);
        Assert.Equal(await changed.Content.ReadAsStringAsync(), await unconditional.Content.ReadAsStringAsync());

        client.DefaultRequestHeaders.IfNoneMatch.Add(changed.Headers.ETag);
        using var unchanged = await client.GetAsync("/api/mobile/sync-state");
        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);
        Assert.Equal(changed.Headers.ETag, unchanged.Headers.ETag);
        Assert.Empty(await unchanged.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Sync_state_requires_a_valid_session()
    {
        await using var factory = new SyncApiFactory();
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/mobile/sync-state");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private sealed class SyncApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"mobile-sync-{Guid.NewGuid():N}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<TravelCompanionDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<TravelCompanionDbContext>>();
                services.AddDbContext<TravelCompanionDbContext>(options => options.UseInMemoryDatabase(_databaseName));
            });
        }

        public async Task<SeedResult> SeedAsync(bool free = false)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
            var sessions = scope.ServiceProvider.GetRequiredService<UserSessionService>();
            var destination = new Destination
            {
                Id = Guid.NewGuid(), Name = "Japan", Slug = "japan", Country = "Japan",
                HeroImageUrl = string.Empty, ShortDescription = "Test"
            };
            var user = new AppUser
            {
                Id = Guid.NewGuid(), Email = "sync@example.test", DisplayName = "Sync", PasswordHash = string.Empty
            };
            var trip = new Trip
            {
                Id = Guid.NewGuid(), AppUserId = user.Id, AppUser = user, DestinationId = destination.Id,
                Destination = destination, TravelerName = "Sync", StartsOn = new(2026, 9, 1), EndsOn = new(2026, 9, 7),
                PlanRevision = 7, PublicationStatus = TripPublicationStatus.Published
            };
            db.AddRange(destination, user, trip);
            if (free)
            {
                trip.ExperienceMode = ExperienceMode.SelfServiceBuilder;
                db.BuilderAccessGrants.Add(new BuilderAccessGrant
                {
                    Id = Guid.NewGuid(), AppUserId = user.Id, DestinationId = destination.Id, TripId = trip.Id,
                    IsTrial = true, FreePolicy = FreeAccessPolicy.TimedTrial, Status = BuilderAccessStatus.Active
                });
                scope.ServiceProvider.GetRequiredService<IOptions<FreePreviewOptions>>().Value.AssistantRequestLimit = 3;
            }
            db.MobileDataVersions.AddRange(
                new MobileDataVersion { Scope = MobileDataVersionScopes.Catalog(destination.Id), Version = 4 },
                new MobileDataVersion { Scope = MobileDataVersionScopes.Documents(trip.Id), Version = 3 },
                new MobileDataVersion { Scope = MobileDataVersionScopes.Today(user.Id), Version = 2 });
            await db.SaveChangesAsync();
            var (_, token) = await sessions.CreateSessionAsync(user, tripId: trip.Id,
                accessMode: free ? SessionAccessMode.FreeMapPreview : SessionAccessMode.Trip);
            return new SeedResult(token, trip.Id);
        }
    }

    private sealed record SeedResult(string Token, Guid TripId);
}
