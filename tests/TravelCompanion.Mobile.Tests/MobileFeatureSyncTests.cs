extern alias Sync;

using System.Text.Json;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using S = Sync::TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class MobileFeatureSyncTests
{
    private static readonly MobileFeatureFlagsDto Enabled = new(true, true, true, true, true, true, 1);
    private static readonly MobileFeatureFlagsDto Disabled = new(Revision: 2);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Manual_refresh_bypasses_the_interval_and_304_keeps_flags_without_invalidating_catalogs(bool free)
    {
        var f = await MobileSyncFixture.SeedAsync(free);
        f.Api.State = f.Api.State with { Features = Enabled };
        await f.Coordinator.SynchronizeAsync();
        Assert.Empty(f.Api.Responses);
        Assert.Equal(new MobileFeatureFlagsDto(), f.Session.Features);

        Assert.True(await f.Coordinator.RefreshSettingsAsync());
        Assert.Equal(Enabled, f.Session.Features);
        Assert.True(await f.Coordinator.RefreshSettingsAsync());
        Assert.Equal(Enabled, f.Session.Features);
        f.Api.State = f.Api.State with { Features = Disabled };
        Assert.True(await f.Coordinator.RefreshSettingsAsync());
        Assert.Equal(Disabled, f.Session.Features);
        Assert.Equal([200, 304, 200], f.Api.Responses);
        Assert.Equal(0, f.Discover.Invalidations);
        Assert.Equal(0, f.FreeMap.Clears);
        Assert.Equal(1, f.Downloads);
    }

    [Fact]
    public async Task Startup_activation_reconnection_and_session_requests_revalidate_even_a_recent_check()
    {
        var f = await MobileSyncFixture.SeedAsync();
        var network = S.Connectivity.Current;
        f.Api.State = f.Api.State with { Features = Enabled };
        f.Coordinator.Start();
        f.Coordinator.Start();
        Assert.Equal(Enabled, f.Session.Features);
        network.Notify(S.NetworkAccess.None);
        f.Api.State = f.Api.State with { Features = Disabled };
        Assert.False(await f.Coordinator.RefreshSettingsAsync());
        Assert.Equal(Enabled, f.Session.Features);
        Assert.Single(f.Api.Responses);
        network.Notify(S.NetworkAccess.Internet);
        Assert.Equal(Disabled, f.Session.Features);
        f.Coordinator.TriggerSynchronize();
        f.Session.Token = "replacement";
        f.Session.ContextVersion++;
        f.Session.RequestSync();
        Assert.Null(f.Api.LastSyncETag);
        Assert.Equal([200, 200, 304, 200], f.Api.Responses);
    }

    [Fact]
    public async Task Activation_during_a_normal_replay_revalidates_without_posting_a_second_mutation()
    {
        var f = await MobileSyncFixture.SeedAsync();
        var item = MobileSyncFixture.Item("Museum", 10);
        await f.EnqueueAsync(item);
        f.Api.SaveHandler = (_, _) =>
        {
            f.Api.State = f.Api.State with { Features = Enabled };
            f.Coordinator.TriggerSynchronize();
            return Task.FromResult<SaveItineraryItemResponse?>(new(true, "", item, 2));
        };
        var result = await f.Coordinator.SynchronizeAsync();
        Assert.Equal(1, result.Succeeded);
        Assert.Equal(Enabled, f.Session.Features);
        Assert.Single(f.Api.Responses);
        Assert.Single(f.Api.Saves);
    }

    [Theory]
    [InlineData(S.ApiCallStatus.TransientFailure)]
    [InlineData(S.ApiCallStatus.InvalidResponse)]
    public async Task Cached_fallback_never_reports_a_successful_manual_refresh(S.ApiCallStatus failure)
    {
        var f = await MobileSyncFixture.SeedAsync();
        f.Api.State = f.Api.State with { Features = Enabled };
        Assert.True(await f.Coordinator.RefreshSettingsAsync());
        f.Restart();
        f.Api.SyncStatus = failure;
        Assert.False(await f.Coordinator.RefreshSettingsAsync());
        Assert.Equal(Enabled, f.Session.Features);
        f.Api.SyncStatus = S.ApiCallStatus.Success;
        Assert.True(await f.Coordinator.RefreshSettingsAsync());
        Assert.Equal(304, f.Api.Responses.Last());
    }

    [Theory]
    [InlineData(S.ApiCallStatus.Forbidden)]
    [InlineData(S.ApiCallStatus.Unauthorized)]
    public async Task Denial_disables_features_until_a_fresh_authorized_response(S.ApiCallStatus failure)
    {
        var f = await MobileSyncFixture.SeedAsync();
        f.Api.State = f.Api.State with { Features = Enabled };
        Assert.True(await f.Coordinator.RefreshSettingsAsync());
        f.Api.SyncStatus = failure;
        Assert.False(await f.Coordinator.RefreshSettingsAsync());
        Assert.Equal(failure != S.ApiCallStatus.Unauthorized, f.Session.HasKnownValidAccess);
        Assert.Equal(new MobileFeatureFlagsDto(), f.Session.Features);
        f.Restart();
        f.Api.SyncStatus = S.ApiCallStatus.TransientFailure;
        Assert.False(await f.Coordinator.RefreshSettingsAsync());
        Assert.Null((await f.State.GetCachedStateAsync())?.Features);
        Assert.Null((await f.State.CheckAsync())?.Current.Features);
        Assert.Null(f.Api.LastSyncETag);
        Assert.Equal(new MobileFeatureFlagsDto(), f.Session.Features);
        f.Api.SyncStatus = S.ApiCallStatus.Success;
        Assert.True(await f.Coordinator.RefreshSettingsAsync());
        Assert.Null(f.Api.LastSyncETag);
        Assert.Equal(Enabled, f.Session.Features);
    }

    [Theory]
    [InlineData("denied")]
    [InlineData("replacement")]
    [InlineData("trip")]
    public async Task Late_success_cannot_enable_features_after_revocation_or_context_change(string reason)
    {
        var f = await MobileSyncFixture.SeedAsync();
        f.Api.State = f.Api.State with { Features = Enabled };
        f.Api.BeforeSyncResponse = () =>
        {
            if (reason == "denied") f.Session.ExpireIfCurrent(f.Session.ContextVersion);
            else
            {
                if (reason == "trip") f.Session.CurrentTripId = Guid.NewGuid();
                else f.Session.Token = "replacement";
                f.Session.ContextVersion++;
            }
            return Task.CompletedTask;
        };
        Assert.False(await f.Coordinator.RefreshSettingsAsync());
        Assert.Equal(new MobileFeatureFlagsDto(), f.Session.Features);
        Assert.Null((await f.State.GetCachedStateAsync())?.Features);
        Assert.Equal(reason != "denied", f.Session.HasKnownValidAccess);
    }

    [Fact]
    public async Task Dismissing_the_manual_refresh_does_not_cancel_or_duplicate_a_shared_request()
    {
        var f = await MobileSyncFixture.SeedAsync();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.State = f.Api.State with { Features = Enabled };
        f.Api.BeforeSyncResponse = () => release.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var cts = new CancellationTokenSource();
        var manual = f.Coordinator.RefreshSettingsAsync(cts.Token);
        var joined = f.Coordinator.RefreshSettingsAsync();
        cts.Cancel();
        try { await Assert.ThrowsAnyAsync<OperationCanceledException>(() => manual); }
        finally { release.TrySetResult(); }
        Assert.True(await joined);
        Assert.Single(f.Api.Responses);
        Assert.Equal(Enabled, f.Session.Features);
    }

    private static AuthSessionDto Login() => new(Guid.NewGuid(), "features@example.invalid", "Test",
        false, "synthetic-token", Guid.NewGuid(), AccessMode: SessionAccessMode.FreeMapPreview,
        ExperienceMode: ExperienceMode.SelfServiceBuilder, Capabilities: new(false, true, true, false, false),
        TrialAccess: new(true, TrialAccessState.Editing, null, null, 2, 20, "EUR", null)
            { FreePolicy = FreeAccessPolicy.PersistentFree });

    private static MobileSyncStateDto State(AuthSessionDto login) => new(login.Capabilities!,
        DateTimeOffset.UtcNow.AddDays(1), login.TripId, null, null, 1, 1, 1, 1, 1,
        TrialAccess: login.TrialAccess, AccessMode: login.AccessMode, Features: Enabled);

    [Fact]
    public async Task Login_and_trip_changes_request_sync_but_applying_the_result_never_requests_another()
    {
        var session = new AuthSessionService(new TravelCompanionApiClient());
        var login = Login();
        var changes = 0;
        var requests = 0;
        session.StateChanged += (_, _) => changes++;
        session.SyncRequested += (_, _) => requests++;
        try
        {
            await session.SaveAsync(login);
            var version = session.ContextVersion;
            session.ApplySyncState(State(login));
            session.ApplySyncState(State(login) with { Features = Disabled });
            Assert.Equal(Disabled, session.Features);
            Assert.Equal(version, session.ContextVersion);
            Assert.Equal(3, changes);
            Assert.Equal(1, requests);
            session.MarkTripConfigured(Guid.NewGuid());
            Assert.False(session.HasFeatureSettings);
            Assert.Equal(2, requests);
            session.MarkTripDeleted();
            Assert.Equal(3, requests);
        }
        finally { session.Clear(); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Denied_session_rejects_an_earlier_reply_without_invalidating_the_edit_context(bool expired)
    {
        var session = new AuthSessionService(new TravelCompanionApiClient());
        var login = Login();
        try
        {
            await session.SaveAsync(login);
            session.ApplySyncState(State(login));
            var version = session.ContextVersion;
            var denials = session.AccessDenials;
            if (expired) session.ExpireIfCurrent(version);
            else session.HideFeaturesIfCurrent(version);
            Assert.Equal(version, session.ContextVersion);
            Assert.Null(session.TryApplySyncState(State(login), version, denials));
            Assert.False(session.HasFeatureSettings);
            Assert.Equal(!expired, session.HasKnownValidAccess);
        }
        finally { session.Clear(); }
    }

    [Fact]
    public async Task Offline_restart_reads_only_matching_environment_trip_and_login_even_for_the_same_account()
    {
        var api = new TravelCompanionApiClient();
        var session = new AuthSessionService(api);
        var login = Login();
        try
        {
            await session.SaveAsync(login);
            Assert.False(session.HasFeatureSettings);
            session.ApplySyncState(State(login));
            var stored = Preferences.Default.Get("auth_mobile_features", "");
            Assert.DoesNotContain(login.Token, stored);
            Assert.Equal(Enabled, new AuthSessionService(api).Features);
            var other = new TravelCompanionApiClient { BaseAddress = new("https://another.invalid/") };
            Assert.False(new AuthSessionService(other).HasFeatureSettings);
            Assert.Equal(Enabled, new AuthSessionService(api).Features);
            var oldVersion = session.ContextVersion;
            await session.SaveAsync(login);
            Assert.Null(session.TryApplySyncState(State(login), oldVersion, session.AccessDenials));
            Preferences.Default.Set("auth_mobile_features", stored);
            Assert.False(new AuthSessionService(api).HasFeatureSettings);
            session.ApplySyncState(State(login));
            Assert.True(session.HasFeatureSettings);
            session.MarkTripConfigured(Guid.NewGuid());
            session.ApplySyncState(State(login));
            Assert.False(new AuthSessionService(api).HasFeatureSettings);
        }
        finally { session.Clear(); }
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("revoked")]
    [InlineData("expired-draft")]
    [InlineData("logout")]
    [InlineData("missing")]
    [InlineData("unknown")]
    public async Task Offline_flags_fail_closed_after_expiry_revocation_or_unrecognized_settings(string reason)
    {
        var api = new TravelCompanionApiClient();
        var session = new AuthSessionService(api);
        var login = Login();
        try
        {
            await session.SaveAsync(login);
            var state = State(login);
            session.ApplySyncState(state);
            Assert.Equal(Enabled, new AuthSessionService(api).Features);
            switch (reason)
            {
                case "expired":
                    Preferences.Default.Set("auth_access_expires_at_utc", DateTimeOffset.UtcNow.AddMinutes(-1).ToString("O"));
                    break;
                case "revoked":
                    session.ApplyTrialAccess(login.TrialAccess! with { State = TrialAccessState.Revoked });
                    break;
                case "expired-draft":
                    session.ApplyTrialAccess(login.TrialAccess! with
                    {
                        FreePolicy = FreeAccessPolicy.TimedTrial, DraftExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1)
                    });
                    break;
                case "logout": session.BeginLogout(); break;
                case "missing": session.ApplySyncState(state with { Features = null }); break;
                case "unknown":
                    var flags = JsonSerializer.Deserialize<MobileFeatureFlagsDto>("""{"FutureFeature":true}""");
                    session.ApplySyncState(state with { Features = flags });
                    break;
            }
            Assert.Equal(new MobileFeatureFlagsDto(), session.Features);
            Assert.Equal(new MobileFeatureFlagsDto(), new AuthSessionService(api).Features);
        }
        finally { session.Clear(); }
    }
}
