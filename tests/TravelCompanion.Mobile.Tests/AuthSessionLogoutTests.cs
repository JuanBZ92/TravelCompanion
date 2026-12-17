using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class AuthSessionLogoutTests
{
    [Theory]
    [InlineData(TravelCompanion.Shared.FreeAccessPolicy.TimedTrial, false)]
    [InlineData(TravelCompanion.Shared.FreeAccessPolicy.PersistentFree, true)]
    public async Task Persistent_free_edits_without_clock_and_policy_survives_app_restart(TravelCompanion.Shared.FreeAccessPolicy policy, bool expected)
    {
        var session = new AuthSessionService();
        try
        {
            await session.SaveAsync(Session() with
            {
                AccessMode = TravelCompanion.Shared.SessionAccessMode.FreeMapPreview,
                ExperienceMode = ExperienceMode.SelfServiceBuilder,
                Capabilities = new(false, true, true, false, false),
                TrialAccess = new(true, TrialAccessState.Editing, null, null, 2, 24.99m, "EUR", null)
                    { FreePolicy = policy, DayImprovementsRemaining = 1 }
            });
            var restarted = new AuthSessionService();
            Assert.Equal(expected, restarted.CanEditItinerary);
            Assert.Equal(policy, restarted.FreePolicy);
            Assert.Equal(1, restarted.DayImprovementsRemaining);
            restarted.ApplyTrialAccess(new(true, TrialAccessState.Revoked, null, null, 0, 24.99m, "EUR", null) { FreePolicy = policy });
            Assert.False(restarted.CanEditItinerary);
        }
        finally { session.Clear(); }
    }

    private static AuthSessionDto Session() => new(Guid.NewGuid(), "test@example.com", "Test", false, "test-token", Guid.NewGuid());

    [Theory]
    [InlineData(ExperienceMode.CuratedPremium, false)]
    [InlineData(ExperienceMode.SelfServiceBuilder, true)]
    public async Task Curated_premium_cannot_edit_even_with_stale_editing_capability(ExperienceMode mode, bool expected)
    {
        var session = new AuthSessionService();
        try
        {
            await session.SaveAsync(Session() with
            {
                ExperienceMode = mode,
                Capabilities = new(true, true, true, false, false, true)
            });
            Assert.Equal(expected, session.CanEditItinerary);
        }
        finally { session.Clear(); }
    }

    [Theory]
    [InlineData(ExperienceMode.CuratedPremium, TravelCompanion.Shared.SessionAccessMode.Trip, true)]
    [InlineData(ExperienceMode.CuratedPremium, TravelCompanion.Shared.SessionAccessMode.FreeMapPreview, false)]
    [InlineData(ExperienceMode.SelfServiceBuilder, TravelCompanion.Shared.SessionAccessMode.Builder, true)]
    [InlineData(ExperienceMode.SelfServiceBuilder, TravelCompanion.Shared.SessionAccessMode.BuilderReadOnly, false)]
    public async Task Assistant_access_is_independent_from_curated_edit_permission(ExperienceMode mode,
        TravelCompanion.Shared.SessionAccessMode access, bool expected)
    {
        var session = new AuthSessionService();
        try
        {
            await session.SaveAsync(Session() with
            {
                ExperienceMode = mode, AccessMode = access,
                Capabilities = new(access == TravelCompanion.Shared.SessionAccessMode.Builder, true, true, false, false)
            });
            Assert.Equal(expected, session.CanUseAssistant);
            Assert.Equal(access == TravelCompanion.Shared.SessionAccessMode.Builder, session.CanEditItinerary);
            Preferences.Default.Set("auth_access_expires_at_utc", DateTimeOffset.UtcNow.AddMinutes(-1).ToString("O"));
            Assert.False(session.CanUseAssistant);
            Assert.False(session.CanEditItinerary);
            session.Clear();
            Assert.False(session.CanUseAssistant);
        }
        finally { session.Clear(); }
    }

    [Fact]
    public async Task Beginning_logout_withdraws_edit_permission_before_credential_cleanup()
    {
        var session = new AuthSessionService();
        try
        {
            await session.SaveAsync(Session() with
            {
                AccessMode = TravelCompanion.Shared.SessionAccessMode.Builder,
                ExperienceMode = ExperienceMode.SelfServiceBuilder
            });
            Assert.True(session.CanEditItinerary);
            session.BeginLogout();
            Assert.False(session.CanEditItinerary);
            Assert.False(new AuthSessionService().CanEditItinerary);
        }
        finally { session.Clear(); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Logout_reads_only_the_outgoing_credential_before_removing_it(bool legacy)
    {
        var session = new AuthSessionService();
        var outgoing = Session();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = new List<string>();
        try
        {
            await session.SaveAsync(outgoing);
            if (legacy)
            {
                SecureStorage.Default.Remove(Preferences.Default.Get("auth_token_storage_key", ""));
                Preferences.Default.Remove("auth_token_storage_key");
                await SecureStorage.Default.SetAsync("auth_token", outgoing.Token);
            }
            SecureStorage.Default.BeforeRead = _ => release.Task;
            var version = session.ContextVersion;
            Task Logout() => session.LogoutAsync(version, id =>
            {
                Assert.Equal(outgoing.UserId, id);
                return Task.CompletedTask;
            }, (token, _) => { calls.Add(token); return Task.CompletedTask; });

            var pending = Logout();
            Assert.False(session.HasSession);
            Assert.Null(await new AuthSessionService().GetTokenAsync());
            await Logout();
            release.SetResult();
            await pending.WaitAsync(TimeSpan.FromSeconds(4));
            Assert.Equal(outgoing.Token, Assert.Single(calls));
            Assert.Null(session.CurrentUserId);
            Assert.Null(await SecureStorage.Default.GetAsync("auth_token"));
        }
        finally { release.TrySetResult(); SecureStorage.Default.BeforeRead = null; session.Clear(); }
    }

    [Theory]
    [InlineData("read")]
    [InlineData("read-error")]
    [InlineData("http")]
    [InlineData("offline")]
    public async Task Logout_bounds_unresponsive_storage_and_http_even_if_the_provider_ignores_cancellation(string failure)
    {
        var session = new AuthSessionService();
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        try
        {
            await session.SaveAsync(Session());
            if (failure.StartsWith("read", StringComparison.Ordinal))
                SecureStorage.Default.BeforeRead = _ => failure == "read" ? pending.Task : throw new IOException();
            await session.LogoutAsync(session.ContextVersion, _ => Task.CompletedTask, (_, _) =>
            {
                attempts++;
                return failure == "http" ? pending.Task : throw new HttpRequestException();
            }).WaitAsync(TimeSpan.FromSeconds(4));
            Assert.False(new AuthSessionService().HasSession);
            Assert.Null(session.CurrentUserId);
            Assert.Equal(failure is "http" or "offline" ? 1 : 0, attempts);
        }
        finally { pending.TrySetResult(); SecureStorage.Default.BeforeRead = null; session.Clear(); }
    }

    [Fact]
    public async Task Failed_navigation_still_attempts_revocation_and_releases_the_next_login()
    {
        var session = new AuthSessionService();
        var outgoing = Session();
        var revoked = new List<string>();
        try
        {
            await session.SaveAsync(outgoing);
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.LogoutAsync(session.ContextVersion,
                _ => throw new InvalidOperationException("navigation"),
                (token, _) => { revoked.Add(token); return Task.CompletedTask; }));
            Assert.Equal(outgoing.Token, Assert.Single(revoked));
            Assert.Null(session.CurrentUserId);
            var incoming = Session();
            await session.SaveAsync(incoming).WaitAsync(TimeSpan.FromSeconds(4));
            Assert.Equal(incoming.UserId, session.CurrentUserId);
        }
        finally { session.Clear(); }
    }

    [Fact]
    public async Task Logout_disables_biometrics_and_token_before_cleanup_even_after_restart()
    {
        var session = new AuthSessionService();
        await session.SaveAsync(Session());
        Assert.True(session.IsBiometricEnabled);
        var version = session.ContextVersion;
        session.BeginLogout();
        Assert.True(session.ContextVersion > version);
        // Native navigation/cleanup can fail here. Persisted account data still exists.
        Assert.NotNull(session.CurrentUserId);
        var restarted = new AuthSessionService();
        Assert.False(restarted.HasSession);
        Assert.False(restarted.IsBiometricEnabled);
        Assert.Null(await restarted.GetTokenAsync());
        session.Clear();
    }

    [Fact]
    public async Task New_explicit_login_reenables_session_after_logout()
    {
        var session = new AuthSessionService();
        await session.SaveAsync(Session());
        session.BeginLogout();
        session.Clear();
        await session.SaveAsync(Session());
        Assert.True(session.HasSession);
        Assert.Equal("test-token", await session.GetTokenAsync());
        session.Clear();
    }

    [Fact]
    public async Task Clear_removes_credentials_and_is_repeatable()
    {
        var session = new AuthSessionService();
        await session.SaveAsync(Session());
        session.Clear();
        session.Clear();
        Assert.False(session.HasSession);
        Assert.False(session.IsBiometricEnabled);
        Assert.Null(session.CurrentUserId);
        Assert.Null(await SecureStorage.Default.GetAsync("auth_token"));
    }
}
