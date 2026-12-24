using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    private const string RedeemPath = "/api/mobile/pass/redeem";
    private const string RecoverPath = "/api/mobile/pass/recover";

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task PassActivation_recovers_the_same_owner_and_draft_without_a_second_claim_or_real_checkout()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var factory = new TrialApiFactory(database.ConnectionString);
        await factory.SeedAsync();
        await using var catalog = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IPlaceSource>(new SyntheticPlaces(
                new YukuCatalogItem("Open", "Synthetic visit", "Tokyo", "place", 35.681m, 139.767m, Free: true)))));
        using var free = catalog.CreateClient();
        var user = await LoginAsync(free, "activation-owner");
        free.DefaultRequestHeaders.Authorization = new("Bearer", user.Token);
        var setup = await ConfigureBetaTripAsync(free, FutureSetup());
        var trip = setup.TripId!.Value;
        var start = setup.ArrivalDate!.Value;
        var visit = await SaveBetaPlanAsync(free, new ItineraryItemMutationRequest(PlaceSelection.IdFor("Open"), null, "Synthetic visit", start,
            "morning", false, null, null, "Tokyo", null, null, null, null, null, setup.Revision, Guid.NewGuid().ToString("N")));
        await using var db = database.Open();
        Assert.False(db.Database.HasPendingModelChanges());
        db.JournalNotes.Add(new JournalNote
        {
            Id = Guid.NewGuid(), TripId = trip, UserId = user.UserId, ActivityId = visit.Id,
            Notes = "Synthetic memory", City = "Tokyo", Date = start, MutationId = Guid.NewGuid(), Revision = 1
        });
        db.TripExpenses.Add(new TripExpense
        {
            Id = Guid.NewGuid(), TripId = trip, UserId = user.UserId, ActivityId = visit.Id,
            Amount = 350, Concept = "Synthetic lunch", Date = start, MutationId = Guid.NewGuid(), Revision = 1
        });
        await db.SaveChangesAsync();

        var request = new RedeemTravelPassRequest("4321", Guid.NewGuid(), trip, user.UserId);
        using var uncertain = await free.PostAsJsonAsync(RecoverPath, request);
        await AssertActivationErrorAsync(uncertain, HttpStatusCode.Conflict, "activation_unconfirmed");
        Assert.Null((await db.BuilderAccessGrants.AsNoTracking().SingleAsync(g => !g.IsTrial)).RedeemedAtUtc);
        var issued = await ActivateAsync(free, RedeemPath, request);
        Assert.Equal(HttpStatusCode.Unauthorized, (await free.GetAsync("/api/mobile/sync-state")).StatusCode);
        using var retry = await free.PostAsJsonAsync(RedeemPath, request);
        Assert.Equal(HttpStatusCode.Unauthorized, retry.StatusCode);
        using var otherTrip = await free.PostAsJsonAsync(RecoverPath, request with { ExpectedTripId = null });
        Assert.Equal(HttpStatusCode.Unauthorized, otherTrip.StatusCode);
        using var wrong = await free.PostAsJsonAsync(RecoverPath, request with { Pin = "1234" });
        await AssertActivationErrorAsync(wrong, HttpStatusCode.UnprocessableEntity, "invalid_pin");
        var recovered = await ActivateAsync(free, RecoverPath, request);
        Assert.NotEqual(issued.Token, recovered.Token);
        using var paid = catalog.CreateClient();
        paid.DefaultRequestHeaders.Authorization = new("Bearer", issued.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await paid.GetAsync("/api/mobile/sync-state")).StatusCode);
        paid.DefaultRequestHeaders.Authorization = new("Bearer", recovered.Token);
        var refreshed = await paid.GetFromJsonAsync<BuilderTripSetupDto>(SetupPath, JsonOptions);
        Assert.Equal(setup.TripId, refreshed!.TripId);
        Assert.Equal(setup.ArrivalDate, refreshed.ArrivalDate);
        Assert.Equal(setup.DepartureDate, refreshed.DepartureDate);
        Assert.Equal(setup.Segments, refreshed.Segments);
        Assert.Equal(visit.Id, Assert.Single((await ReadBetaScheduleAsync(paid)).Items, x => x.Type != ReservationType.Lodging).Id);
        Assert.Contains("Synthetic memory", await paid.GetStringAsync($"/api/mobile/trips/{trip}/journal"));
        Assert.Contains("Synthetic lunch", await paid.GetStringAsync($"/api/mobile/trips/{trip}/expenses"));
        Assert.Single(await db.PassActivations.ToListAsync());
        Assert.Equal(1, await db.AppUserSessions.CountAsync(s => s.UserId == user.UserId && s.RevokedAt == null));
        Assert.False(await db.StorePurchaseTransactions.AnyAsync());
        Assert.False(await db.StorePurchaseIntents.AnyAsync());
        Assert.False(await db.EmailVerificationChallenges.AnyAsync());

        var grant = await db.BuilderAccessGrants.SingleAsync(g => !g.IsTrial);
        grant.RevokedAtUtc = DateTimeOffset.UtcNow;
        grant.Status = BuilderAccessStatus.Revoked;
        await db.SaveChangesAsync();
        using var revoked = await free.PostAsJsonAsync(RecoverPath, request);
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task PassActivation_without_a_trip_is_exclusive_and_deletion_cannot_release_an_already_used_pin()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        using var hasher = new ConcurrentPinHasher();
        await using var factory = new TrialApiFactory(database.ConnectionString, hasher);
        await factory.SeedAsync();
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();
        var one = await LoginAsync(first, "activation-one");
        var two = await LoginAsync(second, "activation-two");
        first.DefaultRequestHeaders.Authorization = new("Bearer", one.Token);
        second.DefaultRequestHeaders.Authorization = new("Bearer", two.Token);
        var a = new RedeemTravelPassRequest("4321", Guid.NewGuid(), null, one.UserId);
        var b = new RedeemTravelPassRequest("4321", Guid.NewGuid(), null, two.UserId);
        var pair = await Task.WhenAll(first.PostAsJsonAsync(RedeemPath, a), second.PostAsJsonAsync(RedeemPath, b));
        using var success = Assert.Single(pair, x => x.StatusCode == HttpStatusCode.OK);
        using var conflict = Assert.Single(pair, x => x.StatusCode == HttpStatusCode.Conflict);
        var (owner, other, request, competing) = pair[0] == success ? (first, second, a, b) : (second, first, b, a);
        await using var db = database.Open();
        Assert.Empty(await db.Trips.ToListAsync());
        Assert.Equal(request.ExpectedUserId, (await db.BuilderAccessGrants.SingleAsync(g => !g.IsTrial)).AppUserId);
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync("/api/mobile/sync-state")).StatusCode);
        var restored = await ActivateAsync(owner, RecoverPath, request);
        Assert.Null(restored.TripId);
        owner.DefaultRequestHeaders.Authorization = new("Bearer", restored.Token);
        var setup = await ConfigureBetaTripAsync(owner, FutureSetup());
        using var remove = new HttpRequestMessage(HttpMethod.Delete, SetupPath)
        {
            Content = JsonContent.Create(new DeleteBuilderTripSetupRequest(setup.TripId!.Value, setup.Revision))
        };
        using var response = await owner.SendAsync(remove);
        response.EnsureSuccessStatusCode();
        Assert.Empty(await db.Trips.ToListAsync());
        Assert.False(await db.PassActivations.AnyAsync());
        using var reused = await other.PostAsJsonAsync(RedeemPath, competing);
        await AssertActivationErrorAsync(reused, HttpStatusCode.UnprocessableEntity, "invalid_pin");
        using var returning = factory.CreateClient();
        var existing = await PostBetaAsync<AuthSessionDto>(returning, "/api/auth/pin-login",
            new PinLoginRequestDto("4321", Guid.NewGuid().ToString("N")));
        Assert.Equal(request.ExpectedUserId, existing.UserId);
        Assert.Null(existing.TripId);
        Assert.True(existing.Capabilities!.RequiresTripSetup);
    }

    [Theory]
    [InlineData("claimed")]
    [InlineData("expired")]
    [InlineData("revoked")]
    [InlineData("assigned")]
    [InlineData("demo")]
    [InlineData("beta")]
    public async Task PassActivation_rejects_unavailable_or_reserved_codes_without_changing_free_access(string reason)
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var client = factory.CreateClient();
        var session = await LoginAsync(client, reason);
        client.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var grant = await db.BuilderAccessGrants.SingleAsync(g => !g.IsTrial);
        var originalOwner = grant.AppUserId;
        switch (reason)
        {
            case "claimed":
                using (var buyer = factory.CreateClient())
                    await PostBetaAsync<AuthSessionDto>(buyer, "/api/auth/pin-login",
                        new PinLoginRequestDto("4321", Guid.NewGuid().ToString("N")));
                break;
            case "expired": grant.ExpiresAtUtc = DateTimeOffset.UtcNow.AddDays(-1); break;
            case "revoked": grant.RevokedAtUtc = DateTimeOffset.UtcNow; break;
            case "assigned": grant.TripId = Guid.NewGuid(); break;
            case "demo": grant.OrderReference = "initial-test-access"; break;
            case "beta": grant.OrderReference = "internal-beta-V7"; break;
        }
        await db.SaveChangesAsync();
        var request = new RedeemTravelPassRequest("4321", Guid.NewGuid(), null, session.UserId);
        using var attempt = await client.PostAsJsonAsync(RedeemPath, request);
        await AssertActivationErrorAsync(attempt, HttpStatusCode.UnprocessableEntity, "invalid_pin");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/mobile/sync-state")).StatusCode);
        Assert.Empty(await db.PassActivations.ToListAsync());
        Assert.Equal(originalOwner, (await db.BuilderAccessGrants.AsNoTracking().SingleAsync(g => !g.IsTrial)).AppUserId);
    }

    [Fact]
    public async Task PassActivation_recovery_requires_same_attempt_owner_and_a_live_paid_session_and_is_rate_limited()
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var client = factory.CreateClient();
        var user = await LoginAsync(client, "receipt-owner");
        client.DefaultRequestHeaders.Authorization = new("Bearer", user.Token);
        var request = new RedeemTravelPassRequest("4321", Guid.NewGuid(), null, user.UserId);
        using var changed = await client.PostAsJsonAsync(RedeemPath, request with { ExpectedTripId = Guid.NewGuid() });
        await AssertActivationErrorAsync(changed, HttpStatusCode.Conflict, "activation_conflict");
        var session = await ActivateAsync(client, RedeemPath, request);
        foreach (var other in new[] { request with { ActivationId = Guid.NewGuid() },
                     request with { ExpectedUserId = Guid.NewGuid() } })
        {
            using var invalid = await client.PostAsJsonAsync(RecoverPath, other);
            Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        }
        using var paid = factory.CreateClient();
        paid.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);
        using var logout = await paid.PostAsync("/api/auth/logout", null);
        logout.EnsureSuccessStatusCode();
        for (int count = 0; count < 3; count++)
        {
            using var revoked = await client.PostAsJsonAsync(RecoverPath, request);
            Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        }
        using var limited = await client.PostAsJsonAsync(RecoverPath, request);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    private static SaveBuilderTripSetupRequest FutureSetup()
    {
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10);
        return new(day, day.AddDays(2), "Asia/Tokyo", 0,
            [new BuilderTripSetupSegmentDto("Tokyo", day, day.AddDays(2), "Synthetic Hotel")]);
    }

    private static async Task<AuthSessionDto> ActivateAsync(HttpClient client, string path, RedeemTravelPassRequest request)
    {
        using var response = await client.PostAsJsonAsync(path, request);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        var session = await response.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.NotNull(session);
        Assert.Equal(request.ExpectedUserId, session.UserId);
        Assert.Equal(request.ExpectedTripId, session.TripId);
        Assert.Equal(SessionAccessMode.Builder, session.AccessMode);
        Assert.Equal(ExperienceMode.SelfServiceBuilder, session.ExperienceMode);
        Assert.True(session.Capabilities?.CanViewFullMap);
        Assert.Equal(request.ExpectedTripId is null, session.Capabilities?.RequiresTripSetup);
        Assert.Equal(TrialAccessState.Paid, session.TrialAccess?.State);
        Assert.False(session.TrialAccess?.IsTrial);
        return session;
    }

    private static async Task AssertActivationErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, body.GetProperty("code").GetString());
        Assert.False(body.TryGetProperty("token", out _));
    }
}
