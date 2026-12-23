using System.Net;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class LoginViewModel(
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    SessionLogoutService logoutService) : ViewModelBase
{
    private string _pin = string.Empty;
    private bool _isEnteringPin;
    private bool _publishing;
    private long? _originVersion;

    public bool IsEnteringPin
    {
        get => _isEnteringPin;
        private set
        {
            if (SetProperty(ref _isEnteringPin, value))
                OnPropertyChanged(nameof(IsWelcome));
        }
    }

    public bool IsWelcome => !IsEnteringPin;
    public bool CanCancel => !_publishing;
    public bool CanUseBiometricUnlock => sessionService.HasSession && sessionService.IsBiometricEnabled;

    public string Pin
    {
        get => _pin;
        set
        {
            var normalized = new string((value ?? string.Empty).Where(char.IsAsciiDigit).Take(6).ToArray());
            if (SetProperty(ref _pin, normalized))
                ErrorMessage = null;
        }
    }

    public void Activate(bool fromTrip)
    {
        if (IsBusy) return;
        _originVersion = fromTrip && sessionService.HasSession ? sessionService.ContextVersion : null;
        Pin = string.Empty;
        ErrorMessage = null;
        IsEnteringPin = fromTrip || sessionService.RequiresLocalUnlock;
        OnPropertyChanged(nameof(CanUseBiometricUnlock));
    }

    public void Deactivate()
    {
        if (!_publishing) CancelLoading();
        Pin = string.Empty;
    }

    [RelayCommand]
    private void EnterPin()
    {
        if (IsBusy) return;
        ErrorMessage = null;
        IsEnteringPin = true;
    }

    [RelayCommand]
    private void AddDigit(string digit)
    {
        if (IsEnteringPin && !IsBusy && digit.Length == 1 && char.IsAsciiDigit(digit[0]) && Pin.Length < 6)
            Pin += digit;
    }

    [RelayCommand]
    private void RemoveDigit()
    {
        if (!IsBusy && Pin.Length > 0) Pin = Pin[..^1];
    }

    [RelayCommand]
    private async Task CancelAsync()
    {
        if (!CanCancel) return;
        CancelLoading();
        Pin = string.Empty;
        ErrorMessage = null;
        if (_originVersion is { } version)
        {
            _originVersion = null;
            if (sessionService.HasSession && sessionService.ContextVersion == version && sessionService.HasKnownValidAccess)
                await Shell.Current.GoToAsync("..");
            else
                await Shell.Current.GoToAsync("//login");
            return;
        }
        IsEnteringPin = false;
    }

    [RelayCommand]
    private Task ExploreFreeAsync() => AuthenticateAsync("0000", explore: true);

    [RelayCommand]
    private Task LoginAsync() => AuthenticateAsync(Pin, explore: false);

    private Task AuthenticateAsync(string pin, bool explore) => LoadAsync(async ct =>
    {
        if (pin.Length is not (4 or 6))
        {
            ErrorMessage = Resource("LoginPinLengthError");
            return;
        }
        if (!explore && _originVersion.HasValue && pin == "0000")
        {
            Pin = string.Empty;
            ErrorMessage = Resource("LoginPinNotFound");
            return;
        }

        var version = sessionService.ContextVersion;
        if (!await CanReplaceSessionAsync(version, ct)) return;
        AuthSessionDto? session;
        try
        {
            session = await apiClient.LoginWithPinAsync(pin, ct);
        }
        catch (HttpRequestException error) when (error.StatusCode is { } status)
        {
            if (IsCurrent(version, ct))
                ErrorMessage = Resource(status switch
                {
                    HttpStatusCode.TooManyRequests => "RevLoginLimit",
                    HttpStatusCode.BadRequest or HttpStatusCode.Forbidden when !explore => "LoginPinNotFound",
                    _ => "RevLoginUnavailable"
                });
            return;
        }
        catch (Exception error) when (IsConnectionError(error))
        {
            if (IsCurrent(version, ct)) ErrorMessage = Resource("RevLoginConnection");
            return;
        }

        if (!IsCurrent(version, ct)) return;
        if (session is null || explore && session.AccessMode != SessionAccessMode.FreeMapPreview
            || !explore && _originVersion.HasValue && session.AccessMode == SessionAccessMode.FreeMapPreview)
        {
            Pin = string.Empty;
            ErrorMessage = Resource(explore ? "RevLoginUnavailable" : "LoginPinNotFound");
            return;
        }

        // Cancellation is safe until the previous credential starts being replaced.
        _publishing = true;
        OnPropertyChanged(nameof(CanCancel));
        try
        {
            if (sessionService.HasSession)
            {
                await logoutService.LogoutAsync();
                if (sessionService.HasSession) return;
                version = sessionService.ContextVersion;
            }

            var saved = await sessionService.SaveIfCurrentAsync(session, version, ct);
            if (saved is not { } current || !IsCurrent(current, ct)) return;
            Pin = string.Empty;
            await logoutService.ResetContentAsync(session.UserId, expectedContextVersion: current, cancellationToken: ct);
            if (!IsCurrent(current, ct)) return;
            if (Shell.Current is AppShell appShell) appShell.ApplySessionTabs(sessionService);

            var route = session.MustChangePassword ? LocalUnlockRouting.ChangePasswordRoute
                : sessionService.IsFreeMapPreview ? "//main/map"
                : AppShell.GetAuthenticatedLandingRoute(sessionService);
            await Shell.Current.GoToAsync(route);
            if (IsCurrent(current, ct) && !session.MustChangePassword && !sessionService.IsFreeMapPreview
                && sessionService.IsBuilder && sessionService.RequiresTripSetup)
                await BuilderSetupNavigation.OpenAsync();
        }
        finally
        {
            _publishing = false;
            OnPropertyChanged(nameof(CanCancel));
        }
    });

    private bool IsCurrent(long version, CancellationToken ct) =>
        !ct.IsCancellationRequested && version == sessionService.ContextVersion;

    private async Task<bool> CanReplaceSessionAsync(long version, CancellationToken ct)
    {
        if (_originVersion is { } origin && (origin != version || !await Shell.Current.DisplayAlertAsync(
            Resource("RevLoginSwitchTitle"), Resource("RevLoginSwitchMessage"),
            Resource("RevLoginSwitch"), Resource("CommonCancel")))) return false;
        return IsCurrent(version, ct);
    }

    [RelayCommand]
    private async Task UnlockWithBiometricsAsync()
    {
        if (!CanUseBiometricUnlock || IsBusy) return;
        await Shell.Current.GoToAsync("//biometric-unlock");
    }

    [RelayCommand]
    private Task RecoverWithEmailAsync() => LoadAsync(async ct =>
    {
#if INTERNAL_BETA || INTERNAL_TESTING
        ErrorMessage = Resource("RevLoginRecoveryUnavailable");
        await Task.CompletedTask;
#else
        var version = sessionService.ContextVersion;
        if (!await CanReplaceSessionAsync(version, ct)) return;
        var email = await Shell.Current.DisplayPromptAsync(
            Resource("AccountRecoverTitle"),
            Resource("AccountRecoverPrompt"),
            Resource("AccountSendCode"),
            Resource("CommonCancel"),
            keyboard: Keyboard.Email);
        if (!IsCurrent(version, ct) || string.IsNullOrWhiteSpace(email)) return;

        var requested = await apiClient.RequestEmailCodeAsync(
            null,
            email,
            System.Globalization.CultureInfo.CurrentUICulture.Name,
            ct);
        if (!IsCurrent(version, ct)) return;
        if (requested is null)
            throw new InvalidOperationException(Resource("AccountCodeSendError"));

        var code = await Shell.Current.DisplayPromptAsync(
            Resource("AccountVerifyTitle"),
            Resource("AccountVerifyPrompt"),
            Resource("AccountVerify"),
            Resource("CommonCancel"),
            keyboard: Keyboard.Numeric,
            maxLength: 6);
        if (!IsCurrent(version, ct) || string.IsNullOrWhiteSpace(code)) return;

        var session = await apiClient.VerifyEmailCodeAsync(
            null, email, new string(code.Where(char.IsDigit).ToArray()), ct);
        if (!IsCurrent(version, ct)) return;
        if (session is null)
            throw new InvalidOperationException(Resource("AccountCodeInvalid"));
        await MauiProgram.Services.GetRequiredService<JournalStore>().TransferLinkedTripAsync(session);
        if (!IsCurrent(version, ct)) return;
        await MauiProgram.Services.GetRequiredService<ExpenseStore>().TransferLinkedTripAsync(session);
        if (!IsCurrent(version, ct)) return;
        await MauiProgram.Services.GetRequiredService<DayPlannerStore>().DiscardLinkedPreviewAsync(session);
        if (!IsCurrent(version, ct)) return;
        if (sessionService.HasSession)
            await logoutService.ResetContentAsync(sessionService.CurrentUserId, expectedContextVersion: version, cancellationToken: ct);
        var saved = await sessionService.SaveIfCurrentAsync(session, version, ct);
        if (saved is not { } current || !IsCurrent(current, ct)) return;
        Pin = string.Empty;
        if (Shell.Current is AppShell appShell) appShell.ApplySessionTabs(sessionService);
        await Shell.Current.GoToAsync(sessionService.MustChangePassword
            ? LocalUnlockRouting.ChangePasswordRoute
            : "//main/account");
#endif
    });

    private static string Resource(string key) => LocalizationResourceManager.Instance.GetString(key);
}
