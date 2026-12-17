using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class LoginViewModel(
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    SessionLogoutService logoutService) : ViewModelBase
{
    private string _pin = string.Empty;

    public string PageTitle => Resource("TabLogin");
    public string LoginExistingTrip => Resource("LoginExistingTrip");
    public string LoginPinHint => Resource("LoginPinHint");
    public string LoginTitle => Resource("LoginTitle");
    public string LoginDescription => Resource("LoginDescription");
    public string LoginFreePreview => Resource("LoginFreePreview");
    public string LoginOpenTrip => Resource("LoginOpenTrip");
    public string LoginBiometric => Resource("LoginBiometric");
    public string LoginRecoverEmail => Resource("LoginRecoverEmail");

    public string Pin
    {
        get => _pin;
        set
        {
            var normalized = new string((value ?? string.Empty)
                .Where(char.IsDigit)
                .Take(6)
                .ToArray());

            if (SetProperty(ref _pin, normalized))
            {
                OnPropertyChanged(nameof(PinLengthText));
            }
        }
    }

    public string PinLengthText => $"{Pin.Length} / 6";

    public bool CanUseBiometricUnlock => sessionService.HasSession && sessionService.IsBiometricEnabled;

    public string CreateTripText => Resource("CreateTrip");
    [RelayCommand]
    private Task CreateTripAsync() => AuthenticateAsync("0000", true);

    [RelayCommand]
    private Task LoginAsync() => AuthenticateAsync(Pin, false);

    private Task AuthenticateAsync(string inputPin, bool createTrip)
    {
        return LoadAsync(async () =>
        {
            var pin = new string(inputPin.Where(char.IsDigit).Take(6).ToArray());
            if (pin.Length is not (4 or 6))
            {
                ErrorMessage = LocalizationResourceManager.Instance.GetString("LoginPinLengthError");
                return;
            }

            var session = await apiClient.LoginWithPinAsync(pin);
            if (session is null)
            {
                ErrorMessage = LocalizationResourceManager.Instance.GetString("LoginPinNotFound");
                return;
            }

            if (sessionService.HasSession)
            {
                await logoutService.LogoutAsync();
            }

            await sessionService.SaveAsync(session);
            // Clear snapshots after saving so capability-bound UI is reset using the
            // newly authenticated tier rather than the previous session.
            await logoutService.ResetContentAsync(session.UserId);
            if (Shell.Current is AppShell appShell)
            {
                appShell.ApplySessionTabs(sessionService);
            }
            Pin = string.Empty;

            var route = session.MustChangePassword
                    ? LocalUnlockRouting.ChangePasswordRoute
                    : AppShell.GetAuthenticatedLandingRoute(sessionService);
            await Shell.Current.GoToAsync(route);
            if (createTrip && sessionService.RequiresTripSetup)
                await BuilderSetupNavigation.OpenAsync();
        });
    }

    [RelayCommand]
    private async Task UnlockWithBiometricsAsync()
    {
        if (!CanUseBiometricUnlock) return;
        await Shell.Current.GoToAsync("//biometric-unlock");
    }

    public void RefreshAuthenticationOptions() => OnPropertyChanged(nameof(CanUseBiometricUnlock));

    [RelayCommand]
    private Task RecoverWithEmailAsync() => LoadAsync(async cancellationToken =>
    {
        var email = await Shell.Current.DisplayPromptAsync(
            Resource("AccountRecoverTitle"),
            Resource("AccountRecoverPrompt"),
            Resource("AccountSendCode"),
            Resource("CommonCancel"),
            keyboard: Keyboard.Email);
        if (string.IsNullOrWhiteSpace(email)) return;

        var requested = await apiClient.RequestEmailCodeAsync(
            null,
            email,
            System.Globalization.CultureInfo.CurrentUICulture.Name,
            cancellationToken);
        if (requested is null)
            throw new InvalidOperationException(Resource("AccountCodeSendError"));

        var code = await Shell.Current.DisplayPromptAsync(
            Resource("AccountVerifyTitle"),
            Resource("AccountVerifyPrompt"),
            Resource("AccountVerify"),
            Resource("CommonCancel"),
            keyboard: Keyboard.Numeric,
            maxLength: 6);
        if (string.IsNullOrWhiteSpace(code)) return;

        var session = await apiClient.VerifyEmailCodeAsync(
            null,
            email,
            new string(code.Where(char.IsDigit).ToArray()),
            cancellationToken) ?? throw new InvalidOperationException(Resource("AccountCodeInvalid"));
        await MauiProgram.Services.GetRequiredService<JournalStore>().TransferLinkedTripAsync(session);
        await MauiProgram.Services.GetRequiredService<ExpenseStore>().TransferLinkedTripAsync(session);
        await MauiProgram.Services.GetRequiredService<DayPlannerStore>().DiscardLinkedPreviewAsync(session);

        if (sessionService.HasSession)
            await logoutService.ResetContentAsync(sessionService.CurrentUserId);
        await sessionService.SaveAsync(session);
        if (Shell.Current is AppShell appShell) appShell.ApplySessionTabs(sessionService);
        await Shell.Current.GoToAsync(sessionService.MustChangePassword
            ? LocalUnlockRouting.ChangePasswordRoute
            : nameof(TravelCompanion.Mobile.Pages.AccountPage));
    });

    private static string Resource(string key) => LocalizationResourceManager.Instance.GetString(key);
}
