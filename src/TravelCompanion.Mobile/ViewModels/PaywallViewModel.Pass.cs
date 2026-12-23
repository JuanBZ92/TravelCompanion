using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class PaywallViewModel
{
    private PassActivation? _activation;
    private bool _isEnteringPin;
    private string _pin = "";

    public bool CanSimulate => !IsBusy && _activation?.Available == true;
    public bool ShowPurchaseOptions => !IsEnteringPin && _activation?.Current == true;
    public bool IsEnteringPin
    {
        get => _isEnteringPin;
        private set
        {
            if (SetProperty(ref _isEnteringPin, value)) OnPropertyChanged(nameof(ShowPurchaseOptions));
        }
    }

    public string Pin
    {
        get => _pin;
        set
        {
            if (SetProperty(ref _pin, value ?? "")) ErrorMessage = null;
        }
    }

    [RelayCommand]
    private Task LoadOfferAsync()
    {
        ResetLoadState();
        _activation = new(sessions, api);
        _offer = null;
        _offerContext = null;
        CanBuy = false;
        DisplayPrice = Pin = "";
        IsEnteringPin = false;
        Benefits.Clear();
        StateText = AccessStatus();
        HasLoaded = true;
        OnPropertyChanged(nameof(ShowPurchaseOptions));
        NotifyOffer();
        return Task.CompletedTask;
    }

    private string AccessStatus()
    {
        if (!sessions.HasSession || sessions.MustChangePassword) return Resource("SetupSessionExpired");
        if (sessions.IsFreeMapPreview)
            return _activation?.NeedsRecovery == true ? Resource("PassRecoveryPending")
                : _activation?.Available == true ? "" : Resource("PassTrialExpired");
        if (!sessions.HasKnownValidAccess) return Resource("AccountAccessExpired");
        if (sessions.AccessMode == SessionAccessMode.BuilderReadOnly) return Resource("AccountAccessReadOnly");
        var active = Resource("AccountAccessPaid");
        return sessions.KnownAccessExpiresAtUtc is { } expiry
            ? active + " · " + string.Format(Resource("AccountExpiresFormat"), expiry.ToLocalTime()) : active;
    }

    public void Leave()
    {
        CancelLoading();
        _activation = null;
        Pin = StateText = "";
        ErrorMessage = null;
        IsEnteringPin = false;
        OnPropertyChanged(nameof(CanSimulate));
        OnPropertyChanged(nameof(ShowPurchaseOptions));
    }

    [RelayCommand]
    private void BeginSimulation()
    {
        if (!CanSimulate) return;
        Pin = "";
        ErrorMessage = null;
        IsEnteringPin = true;
    }

    [RelayCommand]
    private void CancelSimulation()
    {
        CancelLoading();
        Pin = "";
        IsEnteringPin = false;
        ErrorMessage = null;
        StateText = _activation?.NeedsRecovery == true ? Resource("PassRecoveryPending") : "";
    }

    [RelayCommand]
    private Task ExistingPassAsync()
    {
        if (IsBusy || _activation?.Current != true) return Task.CompletedTask;
        Pin = "";
        ErrorMessage = null;
        return Shell.Current.GoToAsync("pin-entry", new ShellNavigationQueryParameters { ["OpenPin"] = true });
    }

    [RelayCommand]
    private Task RedeemCodeAsync()
    {
        if (IsBusy || !IsEnteringPin || _activation is not { } activation) return Task.CompletedTask;
        var pin = Pin;
        Pin = "";
        if (!PassActivation.IsValidPin(pin))
        {
            ErrorMessage = Resource(pin == "0000" ? "PaywallAdminCodeInvalid" : "LoginPinLengthError");
            return Task.CompletedTask;
        }

        return LoadAsync(async ct =>
        {
            StateText = "";
            // ActivateAsync checks the owner and trip before replacing the session.
            // Snapshot the selected day before ResetContentAsync clears the agenda.
            var returnDay = sessions.CurrentTripId.HasValue
                && _entryPoint is not (PaywallEntryPoint.Map or PaywallEntryPoint.Expenses)
                ? MauiProgram.Services.GetService<ScheduleViewModel>()?.SelectedDateForPass : null;
            (PassStatus status, long? version) result;
            try { result = await activation.ActivateAsync(pin, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception)
            {
                // Secure storage can fail after server confirmation. Keep the operation for recovery.
                if (!ct.IsCancellationRequested && activation.Current)
                    ErrorMessage = Resource("PassRecoveryPending");
                return;
            }
            if (result.version is not { } applied)
            {
                if (ct.IsCancellationRequested || !activation.Current) return;
                ErrorMessage = Resource(result.status switch
                {
                    PassStatus.Limited => "RevLoginLimit",
                    PassStatus.Disabled => "PassSimulationDisabled",
                    PassStatus.InvalidPin => "PaywallAdminCodeInvalid",
                    PassStatus.Expired => "PassTrialExpired",
                    PassStatus.Unauthorized => "SetupSessionExpired",
                    PassStatus.Conflict => "PassActivationConflict",
                    PassStatus.Unconfirmed => "PassUnconfirmed",
                    _ => "PassRecoveryPending"
                });
                return;
            }

            // The token is already published. Finish invalidating the old catalog even if
            // the sheet closes, but never redirect a later session or a dismissed page.
            await logout.ResetContentAsync(sessions.CurrentUserId, preservePendingItineraryAction: true,
                expectedContextVersion: applied, retainBuilderTrip: sessions.CurrentTripId);
            if (!sessions.HasSession || sessions.ContextVersion != applied) return;
            MauiProgram.Services.GetService<OfflineSyncCoordinator>()?.TriggerSynchronize();
            if (Shell.Current is AppShell shell) shell.ApplySessionTabs(sessions);
            bool Active() => !ct.IsCancellationRequested && sessions.ContextVersion == applied
                && sessions.HasSession && sessions.HasKnownValidAccess && !sessions.IsFreeMapPreview;
            if (!Active()) return;
            IsEnteringPin = false;
            var setup = sessions.CurrentTripId is null && sessions.RequiresTripSetup;
            if (!setup && _entryPoint == PaywallEntryPoint.Expenses && sessions.CurrentTripId.HasValue)
            {
                await ReturnToExpensesAsync();
                return;
            }
            var route = setup || _entryPoint == PaywallEntryPoint.Map ? "//main/map" : "//main/schedule";
            if (route == "//main/schedule" && returnDay is { } day)
                await Shell.Current.GoToAsync(route, new ShellNavigationQueryParameters
                    { ["InitialDate"] = day, ["PassContext"] = applied });
            else
                await Shell.Current.GoToAsync(route);
            if (setup && sessions.ContextVersion == applied && sessions.HasSession && sessions.HasKnownValidAccess
                && sessions.RequiresTripSetup && sessions.IsBuilder)
                await BuilderSetupNavigation.OpenAsync();
        });
    }
}
