using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task Free_installations_receive_isolated_trials_and_only_selected_recommendations()
    {
        await using var factory = new TrialApiFactory();
        var seed = await factory.SeedAsync();
        using var client = factory.CreateClient();
        var first = await LoginAsync(client, "installation-a");
        var second = await LoginAsync(client, "installation-b");

        Assert.NotEqual(first.UserId, second.UserId);
        Assert.True(first.TrialAccess?.IsTrial);
        Assert.Equal(TrialAccessState.NotStarted, first.TrialAccess?.State);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first.Token);
        var response = await client.PostAsJsonAsync(
            "/api/mobile/places/search",
            new PlaceSearchRequest("ramen"),
            JsonOptions);
        response.EnsureSuccessStatusCode();
        var recommendations = await response.Content.ReadFromJsonAsync<List<RecommendationDto>>(JsonOptions);
        var result = Assert.Single(recommendations!);
        Assert.Equal(seed.InsideRecommendationId, result.Id);
        Assert.DoesNotContain(recommendations!, item => item.Id == seed.OutsideRecommendationId);
        using var locked = await client.GetAsync($"/api/mobile/recommendations/{seed.OutsideRecommendationId}");
        Assert.Equal(HttpStatusCode.NotFound, locked.StatusCode);
        using var unlocked = await client.GetAsync($"/api/mobile/recommendations/{seed.InsideRecommendationId}");
        unlocked.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Free_google_results_cannot_reveal_hidden_or_locked_places()
    {
        await using var factory = new TrialApiFactory();
        var seed = await factory.SeedAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var locked = await db.Recommendations.SingleAsync(r => r.Id == seed.OutsideRecommendationId);
        locked.ProviderPlaceId = "ChIJlocked";
        db.Recommendations.Add(new Recommendation
        {
            Id = Guid.NewGuid(), DestinationId = locked.DestinationId, ProviderPlaceId = "ChIJhidden",
            Title = "Hidden", Category = "Food", Neighborhood = "Tokyo", Description = "", IsCatalogArchived = true
        });
        await db.SaveChangesAsync();
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IGooglePlacesService>(new CatalogGoogleResults())));
        using var client = app.CreateClient();
        var login = await LoginAsync(client, "lookup");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        var token = Guid.NewGuid().ToString();
        var autocomplete = await client.PostAsJsonAsync("/api/mobile/places/autocomplete",
            new PlaceAutocompleteRequest("match", "Tokyo", token));
        autocomplete.EnsureSuccessStatusCode();
        Assert.Equal("ChIJother", Assert.Single((await autocomplete.Content.ReadFromJsonAsync<List<PlaceSuggestionDto>>())!).PlaceId);
        foreach (var id in new[] { "ChIJhidden", "ChIJlocked", "ChIJother" })
        {
            using var response = await client.PostAsJsonAsync("/api/mobile/places/details", new PlaceDetailsRequest(id, token));
            Assert.Equal(id == "ChIJother" ? HttpStatusCode.OK : HttpStatusCode.NotFound, response.StatusCode);
        }
        var results = await client.PostAsJsonAsync("/api/mobile/places/search", new PlaceSearchRequest("match", IncludeGoogle: true));
        results.EnsureSuccessStatusCode();
        Assert.Equal("ChIJother", Assert.Single((await results.Content.ReadFromJsonAsync<List<RecommendationDto>>(JsonOptions))!).ProviderPlaceId);
    }

    [Fact]
    public async Task Free_place_autocomplete_only_offers_the_current_selection_and_keeps_hotel_lookup()
    {
        await using var factory = new TrialApiFactory();
        var seed = await factory.SeedAsync();
        var google = new CatalogGoogleResults();
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IGooglePlacesService>(google)));
        using var client = app.CreateClient();
        var login = await LoginAsync(client, "free-visit-autocomplete");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);

        async Task<List<PlaceSuggestionDto>> Search(string query, PlaceAutocompleteMode mode = PlaceAutocompleteMode.Place)
        {
            using var response = await client.PostAsJsonAsync("/api/mobile/places/autocomplete",
                new PlaceAutocompleteRequest(query, "Tokyo", Guid.NewGuid().ToString(), "es", mode), JsonOptions);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<List<PlaceSuggestionDto>>(JsonOptions))!;
        }

        Assert.Equal(seed.InsideRecommendationId, Assert.Single(await Search("ramen")).RecommendationId);
        Assert.Empty(await Search("outside"));
        Assert.Empty(await Search("unlisted"));
        var national = new PlaceAutocompleteRequest("ramen", "Tokyo", Guid.NewGuid().ToString(), "es",
            PlaceAutocompleteMode.Place) { AllJapan = true };
        foreach (var request in new[] { national, national with { GoogleOnly = true } })
        {
            using var rejected = await client.PostAsJsonAsync("/api/mobile/places/autocomplete", request, JsonOptions);
            Assert.Equal(HttpStatusCode.Forbidden, rejected.StatusCode);
        }
        using var denied = await client.PostAsJsonAsync("/api/mobile/places/details",
            new PlaceDetailsRequest("external", national.SessionToken) { ForActivity = true }, JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(0, google.AutocompleteCalls);
        Assert.NotEmpty(await Search("unlisted", PlaceAutocompleteMode.Hotel));
        Assert.Equal(1, google.AutocompleteCalls);
    }

    private sealed class CatalogGoogleResults : IGooglePlacesService
    {
        private static readonly string[] Ids = ["ChIJhidden", "ChIJlocked", "ChIJother"];
        public int AutocompleteCalls { get; private set; }

        public Task<IReadOnlyList<PlaceSuggestionDto>> AutocompleteAsync(PlaceAutocompleteRequest request, CancellationToken ct)
        {
            AutocompleteCalls++;
            return Task.FromResult<IReadOnlyList<PlaceSuggestionDto>>(Ids.Select(id => new PlaceSuggestionDto(id, "Match", "Tokyo")).ToList());
        }

        public Task<RecommendationDto?> DetailsAsync(Guid destinationId, PlaceDetailsRequest request, CancellationToken ct) =>
            Task.FromResult<RecommendationDto?>(Result(request.PlaceId, destinationId));

        public Task<IReadOnlyList<RecommendationDto>> SearchAsync(Guid destinationId, PlaceSearchRequest request, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<RecommendationDto>>(Ids.Select(id => Result(id, destinationId)).ToList());

        private static RecommendationDto Result(string id, Guid destinationId) =>
            new(Guid.Empty, destinationId, "Match", "Hotel", "Tokyo", "External", [], "unknown",
                35.6m, 139.7m, 60, null, null, ContentAccessLevel.Free, [], null) { Provider = "Google", ProviderPlaceId = id };
    }

    [Fact]
    public async Task Adaptation_requires_pass_even_when_free_day_improvements_remain()
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var client = factory.CreateClient();
        var login = await LoginAsync(client, "adaptation-installation");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);

        var response = await client.PostAsJsonAsync("/api/ai/travel-chat",
            new TravelChatRequest("Adapt day", null, "Tokyo", new DateOnly(2026, 10, 5), null, "es-ES",
                new GuidedTravelActionDto(GuidedTravelActions.FullDay)
                {
                    AdaptationReason = "walk_less", ExpectedRevision = 0
                }), JsonOptions);
        response.EnsureSuccessStatusCode();
        var plan = await response.Content.ReadFromJsonAsync<TravelChatResponse>(JsonOptions);
        Assert.Equal("upgrade", plan?.MissingContext?.Field);
        Assert.Empty(plan!.Cards);
    }

    [Fact]
    public async Task First_setup_save_starts_timer_and_expired_editing_requires_upgrade()
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var client = factory.CreateClient();
        var login = await LoginAsync(client, "timer-installation");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        var arrival = new DateOnly(2026, 10, 5);
        var save = await client.PutAsJsonAsync(
            "/api/mobile/builder/setup",
            new SaveBuilderTripSetupRequest(
                arrival,
                arrival.AddDays(2),
                "Asia/Tokyo",
                0,
                [new BuilderTripSetupSegmentDto("Tokyo", arrival, arrival.AddDays(2))]),
            JsonOptions);
        save.EnsureSuccessStatusCode();
        var setup = await save.Content.ReadFromJsonAsync<BuilderTripSetupDto>(JsonOptions);
        Assert.NotNull(setup?.TripId);
        Assert.Equal(TrialAccessState.Editing, setup.TrialAccess?.State);
        Assert.InRange(
            setup.TrialAccess!.EditingExpiresAtUtc!.Value - DateTimeOffset.UtcNow,
            TimeSpan.FromMinutes(29),
            TimeSpan.FromMinutes(31));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
            var grant = await db.BuilderAccessGrants.SingleAsync(item => item.AppUserId == login.UserId && item.IsTrial);
            grant.TrialEditingExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
            grant.TrialDraftExpiresAtUtc = DateTimeOffset.UtcNow.AddDays(6);
            await db.SaveChangesAsync();
        }

        var blocked = await client.PutAsJsonAsync(
            "/api/mobile/builder/setup",
            new SaveBuilderTripSetupRequest(
                arrival,
                arrival.AddDays(2),
                "Asia/Tokyo",
                setup.Revision,
                [new BuilderTripSetupSegmentDto("Tokyo", arrival, arrival.AddDays(2))]),
            JsonOptions);
        Assert.Equal(HttpStatusCode.PaymentRequired, blocked.StatusCode);
        var status = await blocked.Content.ReadFromJsonAsync<TrialAccessStatusDto>(JsonOptions);
        Assert.Equal(TrialAccessState.ReadOnly, status?.State);
        var improve = await client.PostAsJsonAsync("/api/ai/travel-chat",
            new TravelChatRequest("full day", null, "Tokyo", arrival, null, "es-ES",
                new GuidedTravelActionDto(GuidedTravelActions.FullDay),
                new GuidedPlanCriteriaDto(GuidedTravelCategories.Food, Budget: "low")), JsonOptions);
        improve.EnsureSuccessStatusCode();
        var plan = await improve.Content.ReadFromJsonAsync<TravelChatResponse>(JsonOptions);
        Assert.Equal("upgrade", plan!.MissingContext!.Field);
        Assert.Empty(plan.Cards);

    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Free_full_day_never_returns_a_place_outside_the_free_selection(bool transferDay)
    {
        await using var factory = new TrialApiFactory();
        var seed = await factory.SeedAsync();
        using var client = factory.CreateClient();
        var login = await LoginAsync(client, "full-day-radius");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        var date = new DateOnly(2026, 10, 5);
        var setup = await client.PutAsJsonAsync(
            "/api/mobile/builder/setup",
            new SaveBuilderTripSetupRequest(
                date, date.AddDays(2), "Asia/Tokyo", 0,
                transferDay
                    ? [new BuilderTripSetupSegmentDto("Tokyo", date, date),
                       new BuilderTripSetupSegmentDto("Fukuoka", date, date.AddDays(2))]
                    : [new BuilderTripSetupSegmentDto("Tokyo", date, date.AddDays(2))]),
            JsonOptions);
        setup.EnsureSuccessStatusCode();

        var response = await client.PostAsJsonAsync(
            "/api/ai/travel-chat",
            new TravelChatRequest(
                "full day", null, "Tokyo", date, null, "es-ES",
                new GuidedTravelActionDto(GuidedTravelActions.FullDay, "free-radius-test"),
                new GuidedPlanCriteriaDto(GuidedTravelCategories.Food, Budget: "low")),
            JsonOptions);
        response.EnsureSuccessStatusCode();
        var plan = await response.Content.ReadFromJsonAsync<TravelChatResponse>(JsonOptions);

        Assert.NotNull(plan);
        Assert.NotEmpty(plan.Cards);
        Assert.All(plan.Cards, card => Assert.Equal(seed.InsideRecommendationId.ToString(), card.RecommendationId));
        Assert.DoesNotContain(plan.Cards, card => card.RecommendationId == seed.OutsideRecommendationId.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Retired_planning_features_are_not_available_to_older_clients(bool paidAccount)
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var client = factory.CreateClient();
        var login = await LoginAsync(client, "retired-planning");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        var date = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10);
        using var setupResponse = await client.PutAsJsonAsync(
            "/api/mobile/builder/setup",
            new SaveBuilderTripSetupRequest(
                date, date.AddDays(2), "Asia/Tokyo", 0,
                [new BuilderTripSetupSegmentDto("Tokyo", date, date.AddDays(2))]),
            JsonOptions);
        setupResponse.EnsureSuccessStatusCode();

        if (paidAccount)
        {
            using var redeem = await client.PostAsJsonAsync(
                "/api/mobile/pass/redeem", new RedeemTravelPassRequest("4321"), JsonOptions);
            redeem.EnsureSuccessStatusCode();
            var paid = await redeem.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", paid!.Token);
        }

        var id = Guid.NewGuid();
        var start = new TimeOnly(9, 0);
        var end = new TimeOnly(21, 0);
        (HttpMethod Method, string Path, object? Payload)[] requests =
        [
            (HttpMethod.Post, "/api/mobile/proposals",
                new DayProposalRequestDto(date, DayPlanningGoal.Balance, 0, start, end, "retired-create")),
            (HttpMethod.Get, $"/api/mobile/proposals/{id}", null),
            (HttpMethod.Patch, $"/api/mobile/proposals/{id}", new ReviseDayProposalDto(1, [], [])),
            (HttpMethod.Post, $"/api/mobile/proposals/{id}/apply", new ApplyDayProposalDto(1, 0, "retired-apply")),
            (HttpMethod.Post, $"/api/mobile/proposals/operations/{id}/undo", null),
            (HttpMethod.Get, "/api/mobile/thematic-routes", null),
            (HttpMethod.Post, "/api/mobile/thematic-routes",
                new CreateThematicRouteDto("Legacy route", default, "Tokyo", date, start, end)),
            (HttpMethod.Put, $"/api/mobile/thematic-routes/{id}", new UpdateThematicRouteDto("Legacy route", 1, [])),
            (HttpMethod.Post, $"/api/mobile/thematic-routes/{id}/copy", null),
            (HttpMethod.Post, $"/api/mobile/thematic-routes/{id}/prepare-application",
                new ApplyThematicRouteDto(date, start, end, 0, "retired-route")),
            (HttpMethod.Delete, $"/api/mobile/thematic-routes/{id}?removeActivities=true&expectedRevision=0", null)
        ];

        foreach (var (method, path, payload) in requests)
        {
            using var request = new HttpRequestMessage(method, path);
            if (payload is not null)
                request.Content = JsonContent.Create(payload, payload.GetType(), options: JsonOptions);

            using var response = await client.SendAsync(request);
            // The free-preview guard still blocks thematic routes before the retirement filter.
            var expected = !paidAccount && path.StartsWith("/api/mobile/thematic-routes", StringComparison.Ordinal)
                ? HttpStatusCode.Forbidden : HttpStatusCode.Gone;
            Assert.True(response.StatusCode == expected,
                $"{method} {path}: expected {(int)expected}, got {(int)response.StatusCode}");
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (expected == HttpStatusCode.Gone)
                Assert.Equal("Rutas y reorganización ya no están disponibles. Usa Mejorar el día desde Today.",
                    body.GetProperty("message").GetString());
            else
                Assert.Equal("This session only provides access to the free map preview.",
                    body.GetProperty("title").GetString());
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        Assert.Empty(await db.ItineraryProposals.ToListAsync());
        Assert.Empty(await db.ItineraryOperations.ToListAsync());
        Assert.Empty(await db.ThematicRoutes.ToListAsync());
    }

    [Fact]
    public async Task Long_free_trip_is_allowed_but_day_four_planning_requires_a_pass()
    {
        await using var factory = new TrialApiFactory();
        var seed = await factory.SeedAsync();
        using var client = factory.CreateClient();
        var login = await LoginAsync(client, "long-trip");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        var date = new DateOnly(2026, 10, 5);
        var setup = await client.PutAsJsonAsync("/api/mobile/builder/setup",
            new SaveBuilderTripSetupRequest(date, date.AddDays(9), "Asia/Tokyo", 0,
                [new BuilderTripSetupSegmentDto("Tokyo", date, date.AddDays(9))]), JsonOptions);
        setup.EnsureSuccessStatusCode();
        var response = await client.PostAsJsonAsync("/api/ai/travel-chat",
            new TravelChatRequest("full day", null, "Tokyo", date.AddDays(3), null, "es-ES",
                new GuidedTravelActionDto(GuidedTravelActions.FullDay),
                new GuidedPlanCriteriaDto(GuidedTravelCategories.Food, Budget: "low")), JsonOptions);
        response.EnsureSuccessStatusCode();
        var plan = await response.Content.ReadFromJsonAsync<TravelChatResponse>(JsonOptions);
        Assert.Equal("upgrade", plan!.MissingContext!.Field);
        Assert.Empty(plan.Cards);
        var save = await client.PostAsJsonAsync("/api/ai/save-itinerary-item",
            new SaveItineraryItemRequest(seed.InsideRecommendationId, date.AddDays(3), new TimeOnly(9, 0), null), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, save.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        Assert.Empty(await db.AssistantUsageLeases.ToListAsync());
        Assert.Empty(await db.Reservations.Where(r => r.RecommendationId == seed.InsideRecommendationId).ToListAsync());
    }

    [Theory]
    [InlineData(FreeAccessPolicy.TimedTrial)]
    [InlineData(FreeAccessPolicy.PersistentFree)]
    public async Task Paid_pin_promotes_the_same_draft_to_builder_access(FreeAccessPolicy policy)
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var client = factory.CreateClient();
        var login = await LoginAsync(client, "buyer-installation");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        var arrival = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10);
        var setupResponse = await client.PutAsJsonAsync(
            "/api/mobile/builder/setup",
            new SaveBuilderTripSetupRequest(
                arrival,
                arrival.AddDays(4),
                "Asia/Tokyo",
                0,
                [new BuilderTripSetupSegmentDto("Tokyo", arrival, arrival.AddDays(4))]),
            JsonOptions);
        setupResponse.EnsureSuccessStatusCode();
        var setup = await setupResponse.Content.ReadFromJsonAsync<BuilderTripSetupDto>(JsonOptions);

        using (var policyScope = factory.Services.CreateScope())
        {
            var policyDb = policyScope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
            var trial = await policyDb.BuilderAccessGrants.SingleAsync(item => item.AppUserId == login.UserId && item.IsTrial);
            trial.FreePolicy = policy;
            await policyDb.SaveChangesAsync();
        }

        var redeem = await client.PostAsJsonAsync(
            "/api/mobile/pass/redeem",
            new RedeemTravelPassRequest("4321"),
            JsonOptions);
        redeem.EnsureSuccessStatusCode();
        var paid = await redeem.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.Equal(SessionAccessMode.Builder, paid?.AccessMode);
        Assert.Equal(setup?.TripId, paid?.TripId);
        Assert.Equal(TrialAccessState.Paid, paid?.TrialAccess?.State);
        Assert.False(paid?.TrialAccess?.IsTrial);
        Assert.Equal(policy, paid?.TrialAccess?.FreePolicy);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var grants = await db.BuilderAccessGrants.Where(item => item.AppUserId == login.UserId).ToListAsync();
        Assert.Contains(grants, item => item.IsTrial && item.ConvertedAtUtc.HasValue && item.Status == BuilderAccessStatus.Revoked);
        Assert.Contains(grants, item => !item.IsTrial && item.TripId == setup!.TripId && item.Status == BuilderAccessStatus.Active);
    }

    private static async Task<AuthSessionDto> LoginAsync(HttpClient client, string instanceId)
    {
        client.DefaultRequestHeaders.Authorization = null;
        // Keep readable fixture names stable across logins, in the same format as the mobile client.
        var installation = new Guid(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(instanceId)).AsSpan(0, 16)).ToString("N");
        var response = await client.PostAsJsonAsync(
            "/api/auth/pin-login",
            new PinLoginRequestDto("0000", installation, SupportsPersistentFree: true),
            JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions))!;
    }

    private class TrialApiFactory(string? postgresConnection = null, IPasswordHasher<BuilderAccessGrant>? hasher = null,
        ITransactionalEmailSender? emailSender = null) : WebApplicationFactory<Program>
    {
        private readonly string databaseName = $"free-builder-trial-{Guid.NewGuid():N}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<TravelCompanionDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<TravelCompanionDbContext>>();
                services.AddDbContext<TravelCompanionDbContext>(options =>
                {
                    if (postgresConnection is null) options.UseInMemoryDatabase(databaseName);
                    else options.UseNpgsql(postgresConnection, pg => pg.EnableRetryOnFailure());
                });
                if (hasher is not null) services.AddSingleton(hasher);
                if (emailSender is not null) services.AddSingleton(emailSender);
            });
        }

        public async Task<SeedResult> SeedAsync()
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
            if (await db.Destinations.AnyAsync())
            {
                var existing = await db.Recommendations.OrderBy(item => item.Title).ToListAsync();
                return new(existing[0].Id, existing[1].Id);
            }

            var destination = new Destination
            {
                Id = Guid.NewGuid(),
                Name = "Japón",
                Slug = "japon",
                Country = "Japan",
                TimeZoneId = "Asia/Tokyo",
                HeroImageUrl = string.Empty,
                ShortDescription = string.Empty
            };
            var inside = Recommendation(destination.Id, "Inside ramen", 35.7500m, 139.7671m);
            inside.IsFreePreview = true;
            var outside = Recommendation(destination.Id, "Outside ramen", 35.6815m, 139.7671m);
            var paidAccount = new AppUser
            {
                Id = Guid.NewGuid(),
                Email = "unused-pass@example.test",
                DisplayName = "Unused pass",
                PasswordHash = string.Empty
            };
            var paidGrant = new BuilderAccessGrant
            {
                Id = Guid.NewGuid(),
                AppUserId = paidAccount.Id,
                DestinationId = destination.Id,
                PinHash = string.Empty,
                OrderReference = "test-order"
            };
            paidGrant.PinHash = new PasswordHasher<BuilderAccessGrant>().HashPassword(paidGrant, "4321");
            db.AddRange(
                destination,
                new FreeMapCity
                {
                    Id = Guid.NewGuid(),
                    DestinationId = destination.Id,
                    CitySlug = "tokyo",
                    DisplayName = "Tokyo",
                    CenterLatitude = 35.681236m,
                    CenterLongitude = 139.767125m,
                    FreeRadiusKm = 2m,
                    CoverageRadiusKm = 20m,
                    IsEnabled = true,
                    SortOrder = 1
                },
                paidAccount,
                paidGrant);
            if (!db.Database.IsRelational()) db.AddRange(inside, outside);
            await db.SaveChangesAsync();
            return new(inside.Id, outside.Id);
        }

        private static Recommendation Recommendation(Guid destinationId, string title, decimal latitude, decimal longitude) => new()
        {
            Id = Guid.NewGuid(),
            DestinationId = destinationId,
            ExternalId = title.Replace(' ', '-').ToLowerInvariant(),
            Title = title,
            Category = "Food",
            Neighborhood = "Tokyo",
            Description = "ramen local",
            Tags = ["ramen"],
            PriceLevel = "low",
            Latitude = latitude,
            Longitude = longitude,
            SuggestedDurationMinutes = 60,
            AccessLevel = ContentAccessLevel.Free
        };

        public sealed record SeedResult(Guid InsideRecommendationId, Guid OutsideRecommendationId);
    }
}
