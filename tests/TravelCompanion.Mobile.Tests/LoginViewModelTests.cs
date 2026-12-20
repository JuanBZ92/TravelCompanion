using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class LoginViewModelTests : IDisposable
{
    private readonly Shell _original = Shell.Current;
    private readonly AppShell _shell = new();
    private readonly AuthSessionService _sessions = new();
    private readonly TravelCompanionApiClient _api = new();
    private readonly SessionLogoutService _logout = new();
    private readonly LoginViewModel _login;
    private int _setup;
    private int _revoked;

    public LoginViewModelTests()
    {
        Shell.Current = _shell;
        AppShell.LandingRoute = session => session.IsFreeMapPreview ? "//main/map" : "//main/schedule";
        BuilderSetupNavigation.OnOpen = () => { _setup++; return Task.CompletedTask; };
        _api.Logout = (_, _) => { _revoked++; return Task.CompletedTask; };
        _login = new LoginViewModel(_api, _sessions, _logout);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Free_retries_offline_and_opens_setup_once_only_when_requested(bool needsSetup)
    {
        _api.Login = (_, _) => throw new HttpRequestException();
        await _login.CreateTripCommand.ExecuteAsync(null);
        Assert.True(_login.HasError);
        Assert.False(_sessions.HasSession);
        var delay = new TaskCompletionSource<AuthSessionDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        _api.Login = (_, _) => { calls++; return delay.Task; };
        var pending = _login.CreateTripCommand.ExecuteAsync(null);
        await _login.CreateTripCommand.ExecuteAsync(null);
        Assert.True(_login.IsBusy);
        Assert.Empty(_shell.Navigations);
        delay.SetResult(Preview(needsSetup));
        await pending;
        Assert.False(_login.HasError);
        Assert.True(_sessions.IsFreeMapPreview);
        Assert.Equal(1, calls);
        Assert.Equal(needsSetup ? 1 : 0, _setup);
        Assert.Equal("//main/map", Assert.Single(_shell.Navigations).Route);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(4, true)]
    public async Task Invalid_input_is_not_truncated_or_sent(int length, bool nonNumeric = false)
    {
        var calls = 0;
        _api.Login = (_, _) => { calls++; return Task.FromResult<AuthSessionDto?>(Paid()); };
        _login.Pin = new string(nonNumeric ? 'a' : '5', length);
        await _login.LoginCommand.ExecuteAsync(null);
        Assert.True(_login.HasError);
        Assert.Equal(0, calls);
        _login.Dismiss();
        Assert.False(_login.HasError);
        Assert.True(string.IsNullOrEmpty(_login.Pin));
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(6, false)]
    [InlineData(6, true)]
    public async Task Confirmed_pin_replaces_free_then_cleans_both_contexts_and_routes_once(int length, bool changePassword)
    {
        var preview = Preview();
        await _sessions.SaveAsync(preview);
        var paid = Paid() with { MustChangePassword = changePassword };
        var delay = new TaskCompletionSource<AuthSessionDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        _api.Login = (value, _) => { Assert.Equal(length, value.Length); calls++; return delay.Task; };
        _login.Pin = new string('7', length);
        var pending = _login.LoginCommand.ExecuteAsync(null);
        await _login.LoginCommand.ExecuteAsync(null);
        Assert.Equal(preview.UserId, _sessions.CurrentUserId);
        Assert.Empty(_logout.Resets);
        Assert.Equal(0, _revoked);
        delay.SetResult(paid);
        await pending;
        Assert.False(_login.HasError);
        Assert.Equal(1, calls);
        Assert.Equal(1, _revoked);
        Assert.True(string.IsNullOrEmpty(_login.Pin));
        Assert.Equal(paid.UserId, _sessions.CurrentUserId);
        Assert.False(_sessions.IsFreeMapPreview);
        Assert.Equal([preview.UserId, paid.UserId], _logout.Resets.Select(r => r.UserId));
        Assert.All(_logout.Resets, r => Assert.Equal(_sessions.ContextVersion, r.Version));
        Assert.Equal(1, _shell.SessionTabUpdates);
        Assert.Equal(changePassword ? LocalUnlockRouting.ChangePasswordRoute : "//main/schedule",
            Assert.Single(_shell.Navigations).Route);
        Assert.Equal(0, _setup);
    }

    [Theory]
    [InlineData("rejected")]
    [InlineData("offline")]
    [InlineData("preview")]
    [InlineData("storage")]
    [InlineData("cancelled")]
    public async Task Failed_or_cancelled_switch_preserves_free_without_clearing_drafts(string failure)
    {
        var preview = Preview();
        await _sessions.SaveAsync(preview);
        var original = _sessions.ContextVersion;
        if (failure == "storage") SecureStorage.Default.BeforeSet = (_, _) => throw new IOException();
        var delay = new TaskCompletionSource<AuthSessionDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken request = default;
        _api.Login = (_, ct) => { request = ct; return delay.Task; };
        _login.Pin = new string('3', 6);
        var pending = _login.LoginCommand.ExecuteAsync(null);
        if (failure == "cancelled")
        {
            _login.Dismiss();
            Assert.True(request.IsCancellationRequested);
        }
        if (failure == "offline") delay.SetException(new HttpRequestException());
        else delay.SetResult(failure switch { "rejected" => null, "preview" => Preview(), _ => Paid() });
        await pending;
        Assert.Equal(failure != "cancelled", _login.HasError);
        Assert.True(string.IsNullOrEmpty(_login.Pin));
        Assert.Equal(original, _sessions.ContextVersion);
        Assert.True(_sessions.HasSession && _sessions.IsFreeMapPreview);
        Assert.True(preview.Token == await _sessions.GetTokenAsync());
        Assert.Empty(_logout.Resets);
        Assert.Empty(_shell.Navigations);
        Assert.Equal(0, _revoked);
    }

    [Theory]
    [InlineData("free")]
    [InlineData("pin")]
    [InlineData("recovery")]
    public async Task Stale_success_cannot_replace_a_new_context_or_redirect_it(string entry)
    {
        await _sessions.SaveAsync(Preview());
        var delay = new TaskCompletionSource<AuthSessionDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.Login = (_, _) => delay.Task;
        _api.VerifyEmail = _ => delay.Task;
        _shell.Prompt = _ => Task.FromResult<string?>(new string('4', 6));
        _login.Pin = new string('3', 4);
        var pending = entry switch
        {
            "free" => _login.CreateTripCommand.ExecuteAsync(null),
            "pin" => _login.LoginCommand.ExecuteAsync(null),
            _ => _login.RecoverWithEmailCommand.ExecuteAsync(null)
        };
        var winner = Paid();
        await _sessions.SaveAsync(winner);
        delay.SetResult(entry == "free" ? Preview() : Paid());
        await pending;
        Assert.Equal(winner.UserId, _sessions.CurrentUserId);
        Assert.Equal(0, _revoked);
        Assert.Empty(_logout.Resets);
        Assert.Empty(_shell.Navigations);
    }

    [Fact]
    public async Task Delayed_revocation_does_not_hold_the_new_session_or_its_navigation()
    {
        var preview = Preview();
        await _sessions.SaveAsync(preview);
        var previousKey = Preferences.Default.Get("auth_token_storage_key", string.Empty);
        var paid = Paid();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var notified = false;
        var revokedOutgoing = false;
        _sessions.StateChanged += (_, _) => notified = _sessions.CurrentUserId == paid.UserId;
        _api.Login = (_, _) => Task.FromResult<AuthSessionDto?>(paid);
        _api.Logout = async (token, _) =>
        {
            revokedOutgoing = token == preview.Token && notified;
            await release.Task;
            throw new HttpRequestException();
        };
        _login.Pin = new string('3', 4);
        var pending = _login.LoginCommand.ExecuteAsync(null);
        var next = Paid();
        try
        {
            Assert.False(pending.IsCompleted);
            Assert.True(_login.IsSwitchCommitted);
            Assert.True(revokedOutgoing);
            Assert.True(await SecureStorage.Default.GetAsync(previousKey) is null);
            Assert.True(paid.Token == await _sessions.GetTokenAsync());
            Assert.Equal("//main/schedule", Assert.Single(_shell.Navigations).Route);
            // This synchronous fake store can only be blocked by the session write gate.
            var replacement = _sessions.SaveAsync(next);
            Assert.True(replacement.IsCompletedSuccessfully);
            await replacement;
        }
        finally
        {
            release.TrySetResult();
            await pending;
        }
        Assert.False(_login.HasError);
        Assert.False(_login.IsSwitchCommitted);
        Assert.True(next.Token == await _sessions.GetTokenAsync());
        Assert.Single(_shell.Navigations);
    }

    [Fact]
    public async Task Failed_activation_still_observes_revocation_and_removes_the_outgoing_token()
    {
        await _sessions.SaveAsync(Preview());
        var previousKey = Preferences.Default.Get("auth_token_storage_key", string.Empty);
        var paid = Paid();
        _api.Login = (_, _) => Task.FromResult<AuthSessionDto?>(paid);
        _logout.Reset = () => throw new IOException();
        _login.Pin = new string('3', 4);
        await _login.LoginCommand.ExecuteAsync(null);
        Assert.True(_login.HasError);
        Assert.False(_login.IsSwitchCommitted);
        Assert.Equal(1, _revoked);
        Assert.True(await SecureStorage.Default.GetAsync(previousKey) is null);
        Assert.True(paid.Token == await _sessions.GetTokenAsync());
    }

    [Fact]
    public async Task Reentering_free_refreshes_the_session_without_opening_a_configured_trip_twice()
    {
        var existing = Preview();
        await _sessions.SaveAsync(existing);
        var renewed = existing with { Token = Guid.NewGuid().ToString() };
        _api.Login = (_, _) => Task.FromResult<AuthSessionDto?>(renewed);
        await _login.CreateTripCommand.ExecuteAsync(null);
        Assert.True(renewed.Token == await _sessions.GetTokenAsync());
        Assert.Equal(1, _revoked);
        Assert.Single(_logout.Resets);
        Assert.Single(_shell.Navigations);
        Assert.Equal(0, _setup);
    }

    [Fact]
    public async Task Closing_while_persisting_the_replacement_keeps_the_old_token_and_drafts()
    {
        var preview = Preview();
        await _sessions.SaveAsync(preview);
        var delay = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        SecureStorage.Default.BeforeSet = (_, _) => delay.Task;
        _api.Login = (_, _) => Task.FromResult<AuthSessionDto?>(Paid());
        _login.Pin = new string('3', 4);
        var pending = _login.LoginCommand.ExecuteAsync(null);
        _login.Dismiss();
        delay.SetResult();
        await pending;
        Assert.True(preview.Token == await _sessions.GetTokenAsync());
        Assert.Equal(0, _revoked);
        Assert.Empty(_logout.Resets);
        Assert.Empty(_shell.Navigations);
    }

    [Fact]
    public async Task Replacement_losing_its_context_during_cleanup_never_redirects_the_new_user()
    {
        await _sessions.SaveAsync(Preview());
        _api.Login = (_, _) => Task.FromResult<AuthSessionDto?>(Paid());
        var winner = Paid();
        _logout.Reset = () => _sessions.SaveAsync(winner);
        _login.Pin = new string('3', 4);
        await _login.LoginCommand.ExecuteAsync(null);
        Assert.Equal(winner.UserId, _sessions.CurrentUserId);
        Assert.Single(_logout.Resets);
        Assert.Empty(_shell.Navigations);
    }

    [Fact]
    public async Task Logout_during_encrypted_write_wins_and_blocks_late_navigation()
    {
        await _sessions.SaveAsync(Preview());
        var delay = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        SecureStorage.Default.BeforeSet = (_, _) => delay.Task;
        _api.Login = (_, _) => Task.FromResult<AuthSessionDto?>(Paid());
        _login.Pin = new string('3', 4);
        var pending = _login.LoginCommand.ExecuteAsync(null);
        _sessions.Clear();
        delay.SetResult();
        await pending;
        Assert.False(_sessions.HasSession);
        Assert.Empty(_logout.Resets);
        Assert.Empty(_shell.Navigations);
    }

    private static AuthSessionDto Paid() =>
        new(Guid.NewGuid(), string.Empty, string.Empty, false, Guid.NewGuid().ToString(), Guid.NewGuid());

    private static AuthSessionDto Preview(bool needsSetup = false) => Paid() with
    {
        AccessMode = SessionAccessMode.FreeMapPreview,
        ExperienceMode = ExperienceMode.SelfServiceBuilder,
        TripId = needsSetup ? null : Guid.NewGuid(),
        Capabilities = new(false, true, true, false, needsSetup)
    };

    public void Dispose()
    {
        SecureStorage.Default.BeforeSet = null;
        _sessions.Clear();
        Shell.Current = _original;
        AppShell.LandingRoute = null;
        BuilderSetupNavigation.OnOpen = null;
    }
}

[Collection("Schedule localization")]
public sealed class LoginLocalizationTests
{
    [Theory]
    [InlineData("es", "Japón, a tu ritmo.", "Crear mi viaje", "Volver a tu viaje", "Recuperar el PIN por correo")]
    [InlineData("en-US", "Japan, at your pace.", "Create my trip", "Return to your trip", "Recover my PIN by email")]
    public void Welcome_and_pin_are_localized(string locale, string heading, string create, string pinHeading, string recover)
    {
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(locale);
            Assert.Equal(heading, resources["KyotoLoginTitle"]);
            Assert.Equal(create, resources["KyotoLoginCreate"]);
            Assert.Equal(pinHeading, resources["KyotoPinTitle"]);
            Assert.Equal(recover, resources["KyotoPinRecover"]);
        }
        finally { resources.SetCulture(previous); }
    }
}
