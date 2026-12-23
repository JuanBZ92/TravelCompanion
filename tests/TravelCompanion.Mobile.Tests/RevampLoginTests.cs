using System.Net;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class RevampLoginTests : IDisposable
{
    private readonly AuthSessionService _session = new();
    private readonly TravelCompanionApiClient _api = new();
    private readonly LoginViewModel _vm;
    private readonly AppShell _shell = new();
    private int _setupOpened;

    public RevampLoginTests()
    {
        Shell.Current = _shell;
        _session.Clear();
        var logout = new SessionLogoutService { Logout = () => { _session.Clear(); return Task.CompletedTask; } };
        _vm = new LoginViewModel(_api, _session, logout);
        BuilderSetupNavigation.OnOpen = () => { _setupOpened++; return Task.CompletedTask; };
        _vm.Activate(fromTrip: false);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Free_lands_in_explore_without_opening_setup(bool existingDraft)
    {
        var free = Session() with
        {
            AccessMode = SessionAccessMode.FreeMapPreview,
            ExperienceMode = ExperienceMode.SelfServiceBuilder,
            TripId = existingDraft ? Guid.NewGuid() : null,
            Capabilities = new(false, true, true, false, !existingDraft)
        };
        string? submitted = null;
        _api.LoginWithPin = (pin, _) => { submitted = pin; return Task.FromResult<AuthSessionDto?>(free); };

        Assert.True(_vm.IsWelcome);
        await _vm.ExploreFreeCommand.ExecuteAsync(null);

        Assert.Equal("0000", submitted);
        Assert.True(_session.IsFreeMapPreview);
        Assert.Equal(free.TripId, _session.CurrentTripId);
        Assert.Equal("//main/map", Assert.Single(_shell.Navigations).Route);
        Assert.Equal(0, _setupOpened);
        Assert.Equal(1, _shell.SessionTabUpdates);
    }

    [Theory]
    [InlineData("1234", false, false)]
    [InlineData("012345", false, false)]
    [InlineData("1234", true, false)]
    [InlineData("012345", true, true)]
    public async Task Pin_uses_server_capabilities_and_obeys_password_gate(string pin, bool setup, bool password)
    {
        var dto = Session() with
        {
            MustChangePassword = password, TripId = setup ? null : Guid.NewGuid(),
            AccessMode = SessionAccessMode.Builder, ExperienceMode = ExperienceMode.SelfServiceBuilder,
            Capabilities = new(true, true, true, false, setup)
        };
        string? submitted = null;
        _api.LoginWithPin = (value, _) => { submitted = value; return Task.FromResult<AuthSessionDto?>(dto); };
        _vm.EnterPinCommand.Execute(null);
        foreach (var digit in pin) _vm.AddDigitCommand.Execute(digit.ToString());

        await _vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal(pin, submitted);
        Assert.Empty(_vm.Pin);
        Assert.False(_vm.HasError);
        Assert.Equal(dto.UserId, _session.CurrentUserId);
        Assert.Equal(password ? LocalUnlockRouting.ChangePasswordRoute : AppShell.GetAuthenticatedLandingRoute(_session),
            Assert.Single(_shell.Navigations).Route);
        Assert.Equal(setup && !password ? 1 : 0, _setupOpened);
    }

    [Fact]
    public async Task Keypad_limits_length_and_rejects_incomplete_pin_before_network()
    {
        _vm.EnterPinCommand.Execute(null);
        foreach (var key in "01x23456") _vm.AddDigitCommand.Execute(key.ToString());
        Assert.Equal("012345", _vm.Pin);
        _vm.RemoveDigitCommand.Execute(null);
        await _vm.LoginCommand.ExecuteAsync(null);
        Assert.Equal(LocalizationResourceManager.Instance["LoginPinLengthError"], _vm.ErrorMessage);
        await _vm.CancelCommand.ExecuteAsync(null);
        Assert.True(_vm.IsWelcome);
        Assert.Empty(_vm.Pin);
        Assert.False(_vm.HasError);
        Assert.Empty(_shell.Navigations);
    }

    [Theory]
    [InlineData(401, "LoginPinNotFound")]
    [InlineData(403, "LoginPinNotFound")]
    [InlineData(429, "RevLoginLimit")]
    [InlineData(503, "RevLoginUnavailable")]
    [InlineData(0, "RevLoginConnection")]
    public async Task Denied_limited_and_unavailable_have_distinct_retryable_feedback(int status, string message)
    {
        _api.LoginWithPin = (_, _) => status switch
        {
            401 => Task.FromResult<AuthSessionDto?>(null),
            0 => throw new HttpRequestException("offline"),
            _ => throw new HttpRequestException("server", null, (HttpStatusCode)status)
        };
        _vm.EnterPinCommand.Execute(null);
        _vm.Pin = "1234";
        await _vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal(LocalizationResourceManager.Instance[message], _vm.ErrorMessage);
        Assert.True(_vm.IsEnteringPin);
        Assert.False(_session.HasSession);
        Assert.Empty(_shell.Navigations);
        Assert.False(_vm.IsBusy);
        _api.LoginWithPin = (_, _) => Task.FromResult<AuthSessionDto?>(Session());
        _vm.Pin = "1234";
        await _vm.LoginCommand.ExecuteAsync(null);
        Assert.False(_vm.HasError);
        Assert.Single(_shell.Navigations);
    }

    [Theory]
    [InlineData("back")]
    [InlineData("disappear")]
    [InlineData("another user")]
    public async Task Double_tap_and_late_reply_cannot_override_cancellation_or_a_new_session(string reason)
    {
        var reply = new TaskCompletionSource<AuthSessionDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var token = default(CancellationToken);
        _api.LoginWithPin = (_, ct) => { calls++; token = ct; return reply.Task; };
        _vm.EnterPinCommand.Execute(null);
        _vm.Pin = "1234";
        var first = _vm.LoginCommand.ExecuteAsync(null);
        await _vm.LoginCommand.ExecuteAsync(null);
        var other = Session();
        if (reason == "back") await _vm.CancelCommand.ExecuteAsync(null);
        else if (reason == "disappear") _vm.Deactivate();
        else await _session.SaveAsync(other);
        reply.SetResult(Session());
        await first;

        Assert.Equal(1, calls);
        Assert.Equal(reason != "another user", token.IsCancellationRequested);
        Assert.Equal(reason == "another user" ? other.UserId : (Guid?)null, _session.CurrentUserId);
        Assert.Empty(_shell.Navigations);
        Assert.False(_vm.IsBusy);
        Assert.False(_vm.HasError);
    }

    [Fact]
    public async Task Recovery_respects_the_build_profile_without_sending_email()
    {
        var prompts = 0;
        _shell.Prompt = _ => { prompts++; return Task.FromResult<string?>(null); };
        _vm.EnterPinCommand.Execute(null);
        await _vm.RecoverWithEmailCommand.ExecuteAsync(null);
#if INTERNAL_BETA || INTERNAL_TESTING
        Assert.Equal(0, prompts);
        Assert.Equal(LocalizationResourceManager.Instance["RevLoginRecoveryUnavailable"], _vm.ErrorMessage);
#else
        Assert.Equal(1, prompts);
        Assert.False(_vm.HasError);
#endif
        Assert.Empty(_shell.Navigations);
        Assert.False(_session.HasSession);
    }

    [Fact]
    public async Task Cancel_free_loading_discards_a_late_session_and_allows_retry()
    {
        var reply = new TaskCompletionSource<AuthSessionDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.LoginWithPin = (_, _) => reply.Task;
        var signIn = _vm.ExploreFreeCommand.ExecuteAsync(null);
        await _vm.CancelCommand.ExecuteAsync(null);
        reply.SetResult(Session() with { AccessMode = SessionAccessMode.FreeMapPreview });
        await signIn;
        Assert.True(_vm.IsWelcome);
        Assert.False(_session.HasSession);
        Assert.Empty(_shell.Navigations);
        await _vm.ExploreFreeCommand.ExecuteAsync(null);
        Assert.True(_session.IsFreeMapPreview);
        Assert.Equal("//main/map", Assert.Single(_shell.Navigations).Route);
    }

    [Fact]
    public async Task Cancelling_from_a_trip_pops_the_pin_page_and_preserves_the_original_trip()
    {
        var original = Session();
        await _session.SaveAsync(original);
        _vm.Activate(fromTrip: true);
        Assert.True(_vm.IsEnteringPin);
        _vm.Pin = "1234";
        _shell.Confirm = () => Task.FromResult(false);
        await _vm.LoginCommand.ExecuteAsync(null);
        Assert.False(_vm.HasError);
        Assert.Empty(_shell.Navigations);
        await _vm.CancelCommand.ExecuteAsync(null);
        Assert.Equal("..", Assert.Single(_shell.Navigations).Route);
        Assert.Equal(original.TripId, _session.CurrentTripId);
        Assert.Equal(original.Token, await _session.GetTokenAsync());
        Assert.Empty(_vm.Pin);
    }

    [Fact]
    public async Task Unlock_with_pin_opens_pin_directly_and_does_not_pop_into_protected_content()
    {
        var session = Session();
        await _session.SaveAsync(session);
        try
        {
            _session.SetUnlockMethod(DeviceUnlockMethod.Pin);
            _vm.Activate(fromTrip: false);
            Assert.True(_vm.IsEnteringPin);
            Assert.False(_vm.CanUseBiometricUnlock);
            await _vm.CancelCommand.ExecuteAsync(null);
            Assert.True(_vm.IsWelcome);
            Assert.Empty(_shell.Navigations);
        }
        finally { _session.DeleteUnlockPreference(session.UserId); }
    }

    [Fact]
    public async Task An_existing_pass_login_cannot_replace_the_trip_with_a_guest_session()
    {
        var current = Session();
        await _session.SaveAsync(current);
        _vm.Activate(fromTrip: true);
        _shell.Confirm = () => Task.FromResult(true);
        var requests = 0;
        _api.LoginWithPin = (_, _) =>
        {
            requests++;
            return Task.FromResult<AuthSessionDto?>(Session() with { AccessMode = SessionAccessMode.FreeMapPreview });
        };
        foreach (var pin in new[] { "0000", "012345" })
        {
            _vm.Pin = pin;
            await _vm.LoginCommand.ExecuteAsync(null);
            Assert.Equal(LocalizationResourceManager.Instance["LoginPinNotFound"], _vm.ErrorMessage);
            Assert.Equal(current.Token, await _session.GetTokenAsync());
            Assert.Equal(current.TripId, _session.CurrentTripId);
            Assert.Empty(_shell.Navigations);
        }
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task Confirmed_sign_in_from_a_trip_switches_sessions_only_after_valid_pin()
    {
        var original = Session();
        var replacement = Session();
        await _session.SaveAsync(original);
        _vm.Activate(fromTrip: true);
        _shell.Confirm = () => Task.FromResult(true);
        _api.LoginWithPin = (_, _) => Task.FromResult<AuthSessionDto?>(null);
        _vm.Pin = "1234";
        await _vm.LoginCommand.ExecuteAsync(null);
        Assert.Equal(original.UserId, _session.CurrentUserId);
        _api.LoginWithPin = (_, _) => Task.FromResult<AuthSessionDto?>(replacement);
        _vm.Pin = "123456";
        await _vm.LoginCommand.ExecuteAsync(null);
        Assert.Equal(replacement.UserId, _session.CurrentUserId);
        Assert.Equal(replacement.TripId, _session.CurrentTripId);
        Assert.Equal("//main/schedule", Assert.Single(_shell.Navigations).Route);
    }

    public void Dispose()
    {
        BuilderSetupNavigation.OnOpen = null;
        _session.Clear();
        Shell.Current = new();
    }

    private static AuthSessionDto Session() =>
        new(Guid.NewGuid(), "test@example.invalid", "Test", false, Guid.NewGuid().ToString("N"), Guid.NewGuid());
}
