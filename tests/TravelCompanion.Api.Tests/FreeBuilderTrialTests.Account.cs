using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    [Fact]
    public async Task Logout_revokes_the_presented_token_and_repeating_it_preserves_another_account()
    {
        const string accountPath = "/api/mobile/account";
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var clientA = factory.CreateClient();
        using var clientB = factory.CreateClient();
        var sessionA = await LoginAsync(clientA, "logout-a");
        var sessionB = await LoginAsync(clientB, "logout-b");
        Assert.NotEqual(sessionA.UserId, sessionB.UserId);
        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionA.Token);
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionB.Token);

        var before = await clientA.GetFromJsonAsync<TravelerAccountDto>(accountPath, JsonOptions);
        Assert.NotNull(before);
        Assert.Equal(sessionA.UserId, before.UserId);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var logout = await clientA.PostAsync("/api/auth/logout", null);
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
            using var revoked = await clientA.GetAsync(accountPath);
            Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);

            var other = await clientB.GetFromJsonAsync<TravelerAccountDto>(accountPath, JsonOptions);
            Assert.NotNull(other);
            Assert.Equal(sessionB.UserId, other.UserId);
        }
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_account_consent_requires_a_session_and_controls_subsequent_event_ingestion()
    {
        const string accountPath = "/api/mobile/account";
        const string consentPath = accountPath + "/analytics-consent";
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var factory = new TrialApiFactory(database.ConnectionString);
        await factory.SeedAsync();
        using var client = factory.CreateClient();

        using var unauthorized = await client.PutAsJsonAsync(consentPath, new UpdateAnalyticsConsentDto(true));
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        using var anonymousRead = await client.GetAsync(accountPath);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousRead.StatusCode);

        var session = await LoginAsync(client, "account-consent");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        foreach (var granted in new[] { true, false })
        {
            using var update = await client.PutAsJsonAsync(consentPath, new UpdateAnalyticsConsentDto(granted));
            Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
            var account = await client.GetFromJsonAsync<TravelerAccountDto>(accountPath, JsonOptions);
            Assert.NotNull(account);
            Assert.Equal(session.UserId, account.UserId);
            Assert.Equal(granted, account.BehaviorAnalyticsConsent);

            // A stale client still claims consent. Use a fresh ID so deduplication cannot mask a failure.
            var item = new ProductAnalyticsEventDto(Guid.NewGuid(), "route_viewed", DateTimeOffset.UtcNow,
                "test", null, null, null, null, BehaviorConsent: true);
            using var ingest = await client.PostAsJsonAsync("/api/mobile/conversion/events",
                new ProductAnalyticsBatchDto([item]));
            Assert.Equal(HttpStatusCode.OK, ingest.StatusCode);
            var receipt = await ingest.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(granted ? 1 : 0, receipt.GetProperty("accepted").GetInt32());

            await using var db = database.Open();
            Assert.Equal(granted, await db.ProductAnalyticsEvents.AnyAsync(row => row.EventId == item.EventId));
        }
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_account_consent_withdrawal_survives_lost_ack_and_retry_without_affecting_another_owner()
    {
        const string accountPath = "/api/mobile/account";
        const string consentPath = accountPath + "/analytics-consent";
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var factory = new TrialApiFactory(database.ConnectionString);
        await factory.SeedAsync();
        using var a = factory.CreateClient();
        using var b = factory.CreateClient();
        var first = await LoginAsync(a, "consent-first");
        var second = await LoginAsync(b, "consent-second");
        Assert.NotEqual(first.UserId, second.UserId);
        a.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first.Token);
        b.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second.Token);
        await PutAsync(a, true);
        await PutAsync(b, true);
        await AssertConsentAsync(a, first.UserId, true);
        var queued = Event();

        // Discard the first acknowledgement. Check the committed state before retrying.
        (await a.PutAsJsonAsync(consentPath, new UpdateAnalyticsConsentDto(false))).Dispose();
        await AssertConsentAsync(a, first.UserId, false);
        await AssertIngestionAsync(a, queued, 0);
        await PutAsync(a, false);
        await AssertConsentAsync(a, first.UserId, false);
        await AssertConsentAsync(b, second.UserId, true);
        var stale = Event(); // A fresh ID rules out deduplication as the reason for rejection.
        await AssertIngestionAsync(a, stale, 0);
        var other = Event();
        await AssertIngestionAsync(b, other, 1);

        await PutAsync(a, true);
        await AssertConsentAsync(a, first.UserId, true);
        var fresh = Event();
        await AssertIngestionAsync(a, fresh, 1);

        await using var db = database.Open();
        Guid[] ids = [queued.EventId, stale.EventId, other.EventId, fresh.EventId];
        var owners = await db.ProductAnalyticsEvents.Where(row => ids.Contains(row.EventId))
            .ToDictionaryAsync(row => row.EventId, row => row.AnonymousUserId ?? row.AppUserId);
        Assert.DoesNotContain(queued.EventId, owners.Keys);
        Assert.DoesNotContain(stale.EventId, owners.Keys);
        Assert.Equal(second.UserId, owners[other.EventId]);
        Assert.Equal(first.UserId, owners[fresh.EventId]);

        static ProductAnalyticsEventDto Event() => new(Guid.NewGuid(), "route_viewed", DateTimeOffset.UtcNow,
            "test", null, null, null, null, BehaviorConsent: true);

        static async Task PutAsync(HttpClient client, bool granted)
        {
            using var response = await client.PutAsJsonAsync(consentPath, new UpdateAnalyticsConsentDto(granted));
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        static async Task AssertConsentAsync(HttpClient client, Guid owner, bool expected)
        {
            var account = await client.GetFromJsonAsync<TravelerAccountDto>(accountPath, JsonOptions);
            Assert.NotNull(account);
            Assert.Equal(owner, account.UserId);
            Assert.Equal(expected, account.BehaviorAnalyticsConsent);
        }

        static async Task AssertIngestionAsync(HttpClient client, ProductAnalyticsEventDto item, int accepted)
        {
            using var response = await client.PostAsJsonAsync("/api/mobile/conversion/events",
                new ProductAnalyticsBatchDto([item]));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var receipt = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(accepted, receipt.GetProperty("accepted").GetInt32());
        }
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_account_new_email_is_verified_on_reread_and_the_previous_session_is_revoked()
    {
        const string email = "account-link@example.test";
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        var sender = new AccountEmailSender();
        await using var factory = new TrialApiFactory(database.ConnectionString, emailSender: sender);
        await factory.SeedAsync();
        using var client = factory.CreateClient();
        var session = await LoginAsync(client, "account-link");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);

        using var challenge = await client.PostAsJsonAsync("/api/mobile/account/email/code",
            new RequestEmailCodeDto(email, "es"));
        Assert.Equal(HttpStatusCode.OK, challenge.StatusCode);
        Assert.NotNull(sender.Code);
        using var verify = await client.PostAsJsonAsync("/api/mobile/account/email/verify",
            new VerifyEmailCodeDto(email, sender.Code));
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var verified = await verify.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.NotNull(verified);
        Assert.Equal(session.UserId, verified.UserId);
        Assert.True(verified.EmailVerified);

        using var revoked = await client.GetAsync("/api/mobile/account");
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", verified.Token);
        var account = await client.GetFromJsonAsync<TravelerAccountDto>("/api/mobile/account", JsonOptions);
        Assert.NotNull(account);
        Assert.Equal(session.UserId, account.UserId);
        Assert.Equal(email, account.Email);
        Assert.True(account.EmailVerified);
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_account_lost_verification_response_requires_a_new_challenge_to_recover_the_same_user()
    {
        const string email = "lost-response@example.test";
        const string codePath = "/api/mobile/account/email/code";
        const string verifyPath = "/api/mobile/account/email/verify";
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        var sender = new AccountEmailSender();
        await using var factory = new TrialApiFactory(database.ConnectionString, emailSender: sender);
        await factory.SeedAsync();
        using var client = factory.CreateClient();
        var original = await LoginAsync(client, "account-lost-response");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", original.Token);
        var request = new RequestEmailCodeDto(email, "es");
        using var challenge = await client.PostAsJsonAsync(codePath, request);
        Assert.Equal(HttpStatusCode.OK, challenge.StatusCode);
        Assert.NotNull(sender.Code);
        var firstAttempt = new VerifyEmailCodeDto(email, sender.Code);

        // Discard the response body and its replacement token after the server commits.
        using (var dropped = await client.PostAsJsonAsync(verifyPath, firstAttempt))
            Assert.Equal(HttpStatusCode.OK, dropped.StatusCode);
        await using (var db = database.Open())
        {
            var linked = await db.AppUsers.SingleAsync(user => user.Email == email);
            Assert.Equal(original.UserId, linked.Id);
            Assert.True(linked.EmailVerified);
            Assert.NotNull((await db.EmailVerificationChallenges.SingleAsync()).ConsumedAtUtc);
        }
        using var replay = await client.PostAsJsonAsync(verifyPath, firstAttempt);
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);

        using var fresh = factory.CreateClient();
        using var next = await fresh.PostAsJsonAsync(codePath, request);
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        Assert.NotNull(sender.Code);
        using var recovery = await fresh.PostAsJsonAsync(verifyPath, new VerifyEmailCodeDto(email, sender.Code));
        Assert.Equal(HttpStatusCode.OK, recovery.StatusCode);
        var session = await recovery.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.NotNull(session);
        Assert.Equal(original.UserId, session.UserId);
        fresh.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        var account = await fresh.GetFromJsonAsync<TravelerAccountDto>("/api/mobile/account", JsonOptions);
        Assert.NotNull(account);
        Assert.Equal(original.UserId, account.UserId);
        Assert.Equal(email, account.Email);
        Assert.True(account.EmailVerified);
        await using var read = database.Open();
        Assert.Equal(2, await read.EmailVerificationChallenges.CountAsync(item => item.ConsumedAtUtc != null));
        Assert.Equal(1, await read.AppUserSessions.CountAsync(item => item.UserId == original.UserId && item.RevokedAt == null));
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_verified_session_cannot_request_or_apply_a_replacement_even_with_a_pending_code()
    {
        const string address = "first@example.test";
        const string other = "other@example.test";
        const string requestPath = "/api/mobile/account/email/code";
        const string verifyPath = "/api/mobile/account/email/verify";
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        var sender = new AccountEmailSender();
        await using var factory = new TrialApiFactory(database.ConnectionString, emailSender: sender);
        await factory.SeedAsync();
        using var a = factory.CreateClient();
        using var b = factory.CreateClient();
        var first = await LoginAsync(a, "first-installation");
        var second = await LoginAsync(b, "second-installation");
        a.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first.Token);
        b.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", second.Token);
        using var pending = await b.PostAsJsonAsync(requestPath, new RequestEmailCodeDto(other));
        Assert.Equal(HttpStatusCode.OK, pending.StatusCode);
        var outstanding = new VerifyEmailCodeDto(other, sender.Code!);
        using var sent = await a.PostAsJsonAsync(requestPath, new RequestEmailCodeDto(address));
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        using var linked = await a.PostAsJsonAsync(verifyPath, new VerifyEmailCodeDto(address, sender.Code!));
        var session = await linked.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.NotNull(session);
        Assert.Equal(first.UserId, session.UserId);
        a.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);

        using var denied = await a.PostAsJsonAsync(requestPath, new RequestEmailCodeDto("different@example.test"));
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
        using var rejected = await a.PostAsJsonAsync(verifyPath, outstanding);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        using var accepted = await b.PostAsJsonAsync(verifyPath, outstanding);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var otherSession = await accepted.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.NotNull(otherSession);
        Assert.Equal(second.UserId, otherSession.UserId);
        Assert.Null(otherSession.LinkedFromUserId);
        using var existing = await a.PostAsJsonAsync(requestPath, new RequestEmailCodeDto(other));
        Assert.Equal(HttpStatusCode.BadRequest, existing.StatusCode);
        Assert.Equal(await denied.Content.ReadAsStringAsync(), await existing.Content.ReadAsStringAsync());
        var unchanged = await a.GetFromJsonAsync<TravelerAccountDto>("/api/mobile/account", JsonOptions);
        Assert.Equal(address, unchanged!.Email);
        Assert.Equal(first.UserId, unchanged.UserId);
        await using var read = database.Open();
        Assert.Equal(2, await read.EmailVerificationChallenges.CountAsync());
        Assert.Equal(2, await read.AppUserSessions.CountAsync(s => s.RevokedAt == null
            && (s.UserId == first.UserId || s.UserId == second.UserId)));
    }

    private sealed class AccountEmailSender : ITransactionalEmailSender
    {
        public string? Code { get; private set; }

        public Task SendVerificationCodeAsync(string email, string code, string locale, CancellationToken ct)
        {
            Code = code;
            return Task.CompletedTask;
        }
    }
}
