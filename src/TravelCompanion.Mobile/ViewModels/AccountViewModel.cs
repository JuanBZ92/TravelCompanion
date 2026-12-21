using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class AccountViewModel(
    TravelCompanionApiClient api,
    AuthSessionService sessions,
    SessionLogoutService logout,
    AnalyticsConsentService analyticsConsent,
    ProductAnalyticsQueueService analyticsQueue,
    TripDocumentStore documents,
    BiometricUnlockService biometricUnlock,
    PendingStorePurchaseStore pendingPurchases) : ViewModelBase
{
    private string _email = string.Empty;
    private bool _emailVerified = sessions.EmailVerified;
    private bool _behaviorAnalyticsEnabled = analyticsConsent.IsGranted;
    private Guid? _consentOwner = sessions.CurrentUserId;
    private int _consentChange;

    public ObservableCollection<AccountTripItem> Trips { get; } = [];
    public string PageTitle => Resource("TabAccount");
    public string Email { get => _email; private set => SetProperty(ref _email, value); }
    public bool EmailVerified
    {
        get => _emailVerified;
        private set { if (SetProperty(ref _emailVerified, value)) OnPropertyChanged(nameof(CanVerifyEmail)); }
    }
    public bool CanVerifyEmail => !EmailVerified;
    public bool HasTrips => Trips.Count > 0;
    public bool HasNoTrips => _tripsLoaded && !HasTrips;
    private bool _tripsLoaded;
    private long _loadedVersion = sessions.ContextVersion;
    public AccountTripItem? CurrentTrip => Trips.FirstOrDefault(trip => trip.IsCurrent);
    public bool HasCurrentTrip => CurrentTrip is not null;
    public bool CanShowAccount => sessions.HasSession && !sessions.IsFreeMapPreview
        && _loadedVersion == sessions.ContextVersion;

    private void PublishTrips(bool loaded)
    {
        _tripsLoaded = loaded;
        OnPropertyChanged(nameof(HasTrips));
        OnPropertyChanged(nameof(HasNoTrips));
        OnPropertyChanged(nameof(CurrentTrip));
        OnPropertyChanged(nameof(HasCurrentTrip));
    }

    public void PrepareForSession()
    {
        if (CanShowAccount) return;
        _loadedVersion = sessions.ContextVersion;
        ResetLoadState();
        Email = string.Empty;
        EmailVerified = sessions.EmailVerified;
        Trips.Clear();
        PublishTrips(false);
        RefreshConsent();
    }

    [RelayCommand]
    private async Task OpenCurrentTripAsync()
    {
        if (!CanShowAccount || IsBusy || CurrentTrip is not { } trip || trip.TripId != sessions.CurrentTripId) return;
        await Shell.Current.GoToAsync(AppShell.GetAuthenticatedLandingRoute(sessions));
    }

    public string UnlockMethodLabel => Resource(sessions.PreferredUnlockMethod == DeviceUnlockMethod.Biometric
        ? "AccountUnlockBiometric" : "AccountUnlockPin");
    public string UnlockMethodDescription => Resource(sessions.PreferredUnlockMethod == DeviceUnlockMethod.Biometric
        ? "AccountUnlockBiometricBody" : "AccountUnlockPinBody");
    public bool BehaviorAnalyticsEnabled
    {
        get => _behaviorAnalyticsEnabled;
        set
        {
            if (!sessions.HasSession || sessions.CurrentUserId != _consentOwner || value == _behaviorAnalyticsEnabled) return;
            _behaviorAnalyticsEnabled = value;
            _ = PersistAnalyticsConsentAsync(value, ++_consentChange);
            OnPropertyChanged();
        }
    }

    private sealed class AccountContext(AuthSessionService session)
    {
        public long Version { get; private set; } = session.ContextVersion;
        public Guid? UserId { get; private set; } = session.CurrentUserId;
        public Guid? TripId { get; private set; } = session.CurrentTripId;

        public bool IsCurrent(CancellationToken ct) => !ct.IsCancellationRequested && session.HasSession
            && UserId.HasValue && session.CurrentUserId == UserId && session.CurrentTripId == TripId
            && session.ContextVersion == Version;

        public void Adopt(AuthSessionDto saved, long version)
        {
            UserId = saved.UserId;
            TripId = saved.TripId;
            Version = version;
        }
    }

    private Task LoadForSessionAsync(Func<AccountContext, CancellationToken, Task> action)
    {
        var context = new AccountContext(sessions);
        if (!context.IsCurrent(default)) return Task.CompletedTask;
        return LoadAsync(async ct =>
        {
            try { await action(context, ct); }
            catch (Exception) when (!context.IsCurrent(ct)) { }
            finally
            {
                // A stale completion must not mark the page as loaded or publish an error.
                if (!ct.IsCancellationRequested && !context.IsCurrent(ct)) CancelLoading();
            }
        });
    }

    [RelayCommand]
    private Task LoadAccountAsync()
    {
        PrepareForSession();
        return CanShowAccount ? LoadForSessionAsync(LoadProfileAsync) : Task.CompletedTask;
    }

    private async Task LoadProfileAsync(AccountContext context, CancellationToken ct)
    {
        NotifyUnlockMethod();
        RefreshConsent();
        _ = analyticsQueue.RetryWithdrawalAsync();
        var token = await sessions.GetTokenAsync();
        if (!context.IsCurrent(ct)) return;
        if (string.IsNullOrWhiteSpace(token)) throw new UnauthorizedAccessException();
        await LoadAccountCoreAsync(context, token, ct, includeProfile: true);
    }

    [RelayCommand]
    private Task ChooseUnlockMethodAsync() => LoadAsync(async cancellationToken =>
    {
        var context = sessions.ContextVersion;
        var userId = sessions.CurrentUserId;
        if (!sessions.HasSession || userId is null) return;
        bool Current() => !cancellationToken.IsCancellationRequested && sessions.HasSession
            && sessions.CurrentUserId == userId && sessions.ContextVersion == context;
        try
        {
            var biometric = Resource("AccountUnlockBiometric");
            var pin = Resource("AccountUnlockPin");
            var choice = await Shell.Current.DisplayActionSheetAsync(Resource("AccountUnlockChoose"),
                Resource("CommonCancel"), null, biometric, pin);
            if (!Current() || choice != biometric && choice != pin) return;
            var method = choice == biometric ? DeviceUnlockMethod.Biometric : DeviceUnlockMethod.Pin;
            if (method == sessions.PreferredUnlockMethod && sessions.RequiresLocalUnlock) return;
            if (method == DeviceUnlockMethod.Biometric)
            {
                var available = await biometricUnlock.IsAvailableAsync(cancellationToken);
                if (!Current()) return;
                if (!available) { ErrorMessage = Resource("BiometricUnavailable"); return; }
                var verified = await biometricUnlock.UnlockAsync(cancellationToken);
                if (!Current()) return;
                if (!verified) { ErrorMessage = Resource("BiometricRejected"); return; }
            }
            sessions.SetUnlockMethod(method);
            NotifyUnlockMethod();
            StatusMessage = Resource("AccountUnlockSaved");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception error)
        {
            ClientDiagnostics.Record("account_unlock_preference_failed", exception: error);
            if (Current()) ErrorMessage = Resource("AccountUnlockError");
        }
    });

    private void NotifyUnlockMethod()
    {
        OnPropertyChanged(nameof(UnlockMethodLabel));
        OnPropertyChanged(nameof(UnlockMethodDescription));
    }

    [RelayCommand]
    private Task SelectTripAsync(AccountTripItem? item) => LoadForSessionAsync(async (context, ct) =>
    {
        if (item is null) return;
        var token = await sessions.GetTokenAsync();
        if (!context.IsCurrent(ct)) return;
        if (string.IsNullOrWhiteSpace(token)) throw new UnauthorizedAccessException();
        var session = await api.SelectAccountTripAsync(token, item.TripId, ct);
        if (!context.IsCurrent(ct)) return;
        if (session is null || session.UserId != context.UserId || session.TripId != item.TripId)
            throw new InvalidOperationException(Resource("AccountSelectTripError"));
        if (!await ApplySessionAsync(context, session, ct) || !context.IsCurrent(ct)) return;
        await Shell.Current.GoToAsync(AppShell.GetAuthenticatedLandingRoute(sessions));
    });

    [RelayCommand]
    private Task ArchiveTripAsync(AccountTripItem? item) => LoadForSessionAsync(async (context, ct) =>
    {
        if (item is null || !item.CanArchive) return;
        var confirmed = await Shell.Current.DisplayAlertAsync(Resource("AccountArchiveTitle"),
            Resource("AccountArchiveWarning"), Resource("AccountArchive"), Resource("CommonCancel"));
        if (!confirmed || !context.IsCurrent(ct)) return;
        var token = await sessions.GetTokenAsync();
        if (!context.IsCurrent(ct)) return;
        if (string.IsNullOrWhiteSpace(token)) throw new UnauthorizedAccessException();
        var updated = await api.ArchiveAccountTripAsync(token, item.TripId, ct);
        if (!context.IsCurrent(ct)) return;
        if (updated is null || updated.UserId != context.UserId)
            throw new InvalidOperationException(Resource("AccountArchiveError"));
        if (item.TripId == context.TripId)
        {
            if (!await ApplySessionAsync(context, updated, ct)) return;
            token = updated.Token;
        }
        await LoadAccountCoreAsync(context, token, ct);
    });

    [RelayCommand]
    private Task VerifyEmailAsync() => LoadForSessionAsync(async (context, ct) =>
    {
        if (!CanVerifyEmail || sessions.EmailVerified) return;
        var token = await sessions.GetTokenAsync();
        if (!context.IsCurrent(ct)) return;
        if (string.IsNullOrWhiteSpace(token)) throw new UnauthorizedAccessException();
        var email = await Shell.Current.DisplayPromptAsync(
            Resource("AccountRecoverTitle"), Resource("AccountRecoverPrompt"),
            Resource("AccountSendCode"), Resource("CommonCancel"),
            keyboard: Keyboard.Email);
        if (!context.IsCurrent(ct) || string.IsNullOrWhiteSpace(email)) return;
        var requested = await api.RequestEmailCodeAsync(token, email, System.Globalization.CultureInfo.CurrentUICulture.Name, ct);
        if (!context.IsCurrent(ct)) return;
        if (requested is null) throw new InvalidOperationException(Resource("AccountCodeSendError"));
        var code = await Shell.Current.DisplayPromptAsync(
            Resource("AccountVerifyTitle"), Resource("AccountVerifyPrompt"),
            Resource("AccountVerify"), Resource("CommonCancel"),
            keyboard: Keyboard.Numeric, maxLength: 6);
        if (!context.IsCurrent(ct) || string.IsNullOrWhiteSpace(code)) return;
        var session = await api.VerifyEmailCodeAsync(token, email, new string(code.Where(char.IsDigit).ToArray()), ct);
        if (!context.IsCurrent(ct)) return;
        if (session is null || session.LinkedFromUserId is { } source && source != context.UserId)
            throw new InvalidOperationException(Resource("AccountCodeInvalid"));

        if (session.LinkedFromUserId.HasValue)
        {
            var journal = MauiProgram.Services.GetRequiredService<JournalStore>();
            if (!context.IsCurrent(ct)) return;
            await journal.TransferLinkedTripAsync(session);
            if (!context.IsCurrent(ct)) return;
            var expenses = MauiProgram.Services.GetRequiredService<ExpenseStore>();
            if (!context.IsCurrent(ct)) return;
            await expenses.TransferLinkedTripAsync(session);
            if (!context.IsCurrent(ct)) return;
            var planner = MauiProgram.Services.GetRequiredService<DayPlannerStore>();
            if (!context.IsCurrent(ct)) return;
            await planner.DiscardLinkedPreviewAsync(session);
        }
        if (!await ApplySessionAsync(context, session, ct) || !context.IsCurrent(ct)) return;
        if (sessions.MustChangePassword)
        {
            await Shell.Current.GoToAsync(LocalUnlockRouting.ChangePasswordRoute);
            return;
        }
        Email = session.Email;
        EmailVerified = true;
        await LoadAccountCoreAsync(context, session.Token, ct);
    });

    private async Task<bool> ApplySessionAsync(AccountContext context, AuthSessionDto session, CancellationToken ct)
    {
        if (!context.IsCurrent(ct)) return false;
        await logout.ResetContentAsync(context.UserId, expectedContextVersion: context.Version, cancellationToken: ct);
        if (!context.IsCurrent(ct)) return false;
        var version = await sessions.SaveIfCurrentAsync(session, context.Version, ct);
        if (!version.HasValue) return false;
        context.Adopt(session, version.Value);
        if (!context.IsCurrent(ct)) return false;
        _loadedVersion = version.Value;
        Email = session.Email;
        EmailVerified = session.EmailVerified;
        Trips.Clear();
        PublishTrips(false);
        RefreshConsent();
        if (Shell.Current is AppShell shell) shell.ApplySessionTabs(sessions);
        return true;
    }

    [RelayCommand]
    private async Task DeleteAccountAsync()
    {
        var context = new AccountContext(sessions);
        if (!CanShowAccount || IsBusy || !context.IsCurrent(default)) return;
        var confirmed = await Shell.Current.DisplayAlertAsync(
            Resource("AccountDeleteTitle"), Resource("AccountDeleteWarning"),
            Resource("AccountDeleteConfirm"), Resource("CommonCancel"));
        if (!confirmed || !context.IsCurrent(default)) return;
        await LoadAsync(async cancellationToken =>
        {
            var deletingUserId = sessions.CurrentUserId;
            var deletingContext = sessions.ContextVersion;
            var token = await sessions.GetTokenAsync();
            if (!context.IsCurrent(cancellationToken)) return;
            if (string.IsNullOrWhiteSpace(token) || !await api.DeleteAccountAsync(token, cancellationToken))
                throw new InvalidOperationException(Resource("AccountDeleteError"));
            if (deletingUserId.HasValue) sessions.DeleteUnlockPreference(deletingUserId.Value);
            if (deletingUserId.HasValue) await pendingPurchases.ClearUserAsync(deletingUserId.Value);
            if (deletingUserId.HasValue) { await documents.DeleteAccountAsync(deletingUserId.Value); await MauiProgram.Services.GetRequiredService<JournalStore>().DeleteAccountAsync(deletingUserId.Value); }
            if (deletingUserId.HasValue) await MauiProgram.Services.GetRequiredService<ExpenseStore>().DeleteAccountAsync(deletingUserId.Value);
            if (deletingUserId.HasValue) await MauiProgram.Services.GetRequiredService<DayPlannerStore>().DeleteAccountAsync(deletingUserId.Value);
            if (deletingContext != sessions.ContextVersion) return;
            await logout.LogoutAsync();
            if (Shell.Current is AppShell shell) shell.ApplySessionTabs(sessions);
            await Shell.Current.GoToAsync("//login");
        });
    }

    private async Task LoadAccountCoreAsync(AccountContext context, string token, CancellationToken ct,
        bool includeProfile = false)
    {
        if (!context.IsCurrent(ct)) return;
        var consentAtRequest = analyticsConsent.Capture();
        var account = await api.GetAccountAsync(token, ct);
        if (!context.IsCurrent(ct)) return;
        if (account is null || account.UserId != context.UserId)
            throw new InvalidOperationException(Resource("AccountLoadError"));
        if (includeProfile)
        {
            Email = account.Email;
            EmailVerified = account.EmailVerified;
        }
        if (!context.IsCurrent(ct)) return;
        if (consentAtRequest is { } snapshot && snapshot.UserId == account.UserId)
            analyticsQueue.ApplyProfile(snapshot, account.BehaviorAnalyticsConsent);
        RefreshConsent();
        if (!context.IsCurrent(ct)) return;
        Trips.Clear();
        foreach (var trip in account.Trips)
            Trips.Add(AccountTripItem.From(trip, context.TripId == trip.TripId));
        PublishTrips(true);
    }

    private void RefreshConsent()
    {
        _consentOwner = sessions.CurrentUserId;
        _behaviorAnalyticsEnabled = analyticsConsent.IsGranted;
        OnPropertyChanged(nameof(BehaviorAnalyticsEnabled));
    }

    private async Task PersistAnalyticsConsentAsync(bool granted, int change)
    {
        var context = new AccountContext(sessions);
        var confirmed = await analyticsQueue.SetConsentAsync(granted);
        if (!context.IsCurrent(default) || change != _consentChange) return;
        RefreshConsent();
        StatusMessage = confirmed ? null : Resource(granted ? "AccountAnalyticsNotEnabled" : "AccountAnalyticsPending");
    }

    private static string Resource(string key) => LocalizationResourceManager.Instance.GetString(key);
}

public sealed record AccountTripItem(
    Guid TripId,
    string Name,
    string DateRange,
    string AccessLabel,
    string ExpiryLabel,
    bool IsCurrent,
    bool IsArchived)
{
    public bool CanArchive => !IsArchived;
    public bool HasExpiry => !string.IsNullOrWhiteSpace(ExpiryLabel);

    public static AccountTripItem From(AccountTripDto trip, bool isCurrent)
    {
        var resources = LocalizationResourceManager.Instance;
        var access = resources.GetString($"AccountAccess{trip.AccessState}");
        if (string.IsNullOrWhiteSpace(access) || access.StartsWith("AccountAccess", StringComparison.Ordinal))
            access = trip.AccessState.ToString();
        var expiry = trip.AccessExpiresAtUtc is { } value
            ? string.Format(resources.GetString("AccountExpiresFormat"), value.ToLocalTime())
            : string.Empty;
        var culture = resources.CurrentCulture;
        var spanish = culture.TwoLetterISOLanguageName == "es";
        var sameYear = trip.StartsOn.Year == trip.EndsOn.Year;
        var sameMonth = sameYear && trip.StartsOn.Month == trip.EndsOn.Month;
        var startFormat = spanish
            ? sameMonth ? "%d" : sameYear ? "d 'de' MMMM" : "d 'de' MMMM 'de' yyyy"
            : sameYear ? "MMM d" : "MMM d, yyyy";
        var endFormat = spanish ? "d 'de' MMMM 'de' yyyy" : sameMonth ? "d, yyyy" : "MMM d, yyyy";
        var dates = string.Format(culture, resources["KyotoAccountDateRange"],
            trip.StartsOn.ToString(startFormat, culture), trip.EndsOn.ToString(endFormat, culture));
        return new(trip.TripId, trip.Name, dates, access, expiry, isCurrent, trip.IsArchived);
    }
}
