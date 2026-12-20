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
    private long? _publishingFrom;

    public string PageTitle => Resource("TabLogin");

    public string Pin
    {
        get => _pin;
        set => SetProperty(ref _pin, value ?? string.Empty);
    }

    public bool CanUseBiometricUnlock => sessionService.HasSession && sessionService.IsBiometricEnabled;
    public bool IsSwitchCommitted => IsBusy && _publishingFrom is long origin && origin != sessionService.ContextVersion;

    public void Dismiss()
    {
        ResetLoadState();
        Pin = string.Empty;
    }

    [RelayCommand]
    private Task CreateTripAsync() => AuthenticateAsync("0000", true);

    [RelayCommand]
    private Task LoginAsync() => AuthenticateAsync(Pin, false);

    private Task AuthenticateAsync(string inputPin, bool createTrip)
    {
        return LoadAsync(async cancellationToken =>
        {
            Pin = string.Empty;
            if (inputPin.Length is not (4 or 6) || !inputPin.All(char.IsDigit))
            {
                ErrorMessage = Resource("KyotoPinInvalid");
                return;
            }

            var version = sessionService.ContextVersion;
            var session = await apiClient.LoginWithPinAsync(inputPin, cancellationToken);
            if (cancellationToken.IsCancellationRequested || version != sessionService.ContextVersion) return;
            if (session is null || createTrip != (session.AccessMode == SessionAccessMode.FreeMapPreview))
            {
                ErrorMessage = Resource(createTrip ? "KyotoLoginUnavailable" : "LoginPinNotFound");
                return;
            }

            await EnterSessionAsync(session, version, cancellationToken, createTrip: createTrip);
        });
    }

    private async Task EnterSessionAsync(AuthSessionDto session, long version, CancellationToken cancellationToken,
        bool createTrip = false, bool recovering = false)
    {
        var outgoing = sessionService.HasSession ? sessionService.CurrentUserId : null;
        _publishingFrom = version;
        try
        {
            await sessionService.ReplaceIfCurrentAsync(session, version, cancellationToken, apiClient.LogoutAsync, ActivateAsync);
        }
        finally
        {
            if (_publishingFrom == version) _publishingFrom = null;
        }

        // After publication Shell may remove the presenting page. Finish the switch only for
        // the exact session that won, even when the previous page cancels its pending work.
        async Task ActivateAsync(long published)
        {
            if (outgoing.HasValue && outgoing != session.UserId)
                await logoutService.ResetContentAsync(outgoing, expectedContextVersion: published);
            if (published != sessionService.ContextVersion) return;
            await logoutService.ResetContentAsync(session.UserId, expectedContextVersion: published);
            if (published != sessionService.ContextVersion) return;
            if (Shell.Current is AppShell appShell) appShell.ApplySessionTabs(sessionService);
            var route = session.MustChangePassword ? LocalUnlockRouting.ChangePasswordRoute
                : recovering ? nameof(TravelCompanion.Mobile.Pages.AccountPage)
                : AppShell.GetAuthenticatedLandingRoute(sessionService);
            await Shell.Current.GoToAsync(route);
            if (createTrip && published == sessionService.ContextVersion && !session.MustChangePassword && sessionService.RequiresTripSetup)
                await BuilderSetupNavigation.OpenAsync();
        }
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
        Pin = string.Empty;
        var version = sessionService.ContextVersion;
        bool Current() => !cancellationToken.IsCancellationRequested && version == sessionService.ContextVersion;
        var email = await Shell.Current.DisplayPromptAsync(
            Resource("AccountRecoverTitle"),
            Resource("AccountRecoverPrompt"),
            Resource("AccountSendCode"),
            Resource("CommonCancel"),
            keyboard: Keyboard.Email);
        if (!Current() || string.IsNullOrWhiteSpace(email)) return;

        var requested = await apiClient.RequestEmailCodeAsync(
            null,
            email,
            System.Globalization.CultureInfo.CurrentUICulture.Name,
            cancellationToken);
        if (!Current()) return;
        if (requested is null)
            throw new InvalidOperationException(Resource("AccountCodeSendError"));

        var code = await Shell.Current.DisplayPromptAsync(
            Resource("AccountVerifyTitle"),
            Resource("AccountVerifyPrompt"),
            Resource("AccountVerify"),
            Resource("CommonCancel"),
            keyboard: Keyboard.Numeric,
            maxLength: 6);
        if (!Current() || string.IsNullOrWhiteSpace(code)) return;

        var session = await apiClient.VerifyEmailCodeAsync(
            null,
            email,
            new string(code.Where(char.IsDigit).ToArray()),
            cancellationToken);
        if (!Current()) return;
        if (session is null) throw new InvalidOperationException(Resource("AccountCodeInvalid"));
        if (session.LinkedFromUserId is not null)
        {
            await MauiProgram.Services.GetRequiredService<JournalStore>().TransferLinkedTripAsync(session);
            if (!Current()) return;
            await MauiProgram.Services.GetRequiredService<ExpenseStore>().TransferLinkedTripAsync(session);
            if (!Current()) return;
            await MauiProgram.Services.GetRequiredService<DayPlannerStore>().DiscardLinkedPreviewAsync(session);
        }
        await EnterSessionAsync(session, version, cancellationToken, recovering: true);
    });

    private static string Resource(string key) => LocalizationResourceManager.Instance.GetString(key);
}
