using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class AccountViewModel
{
    private IReadOnlyList<AccountTripDto>? _accountTrips;
    private (Guid? User, Guid? Trip) _owner = (sessions.CurrentUserId, sessions.CurrentTripId);
    private (string Destination, DateOnly Start, DateOnly End)? _localTrip;
    private string _savedStatusKey = "RevAccountChecking";
    private int _localRead;

    private bool CurrentAccount => sessions.HasSession && !sessions.MustChangePassword
        && _owner == (sessions.CurrentUserId, sessions.CurrentTripId);
    private AccountTripDto? ActiveTrip => _accountTrips?.FirstOrDefault(t => t.TripId == _owner.Trip);
    private bool Curated => sessions.AccessMode == SessionAccessMode.Trip
        && sessions.ExperienceMode == ExperienceMode.CuratedPremium;
    public bool HasCurrentTrip => CurrentAccount && _owner.Trip.HasValue;
    public bool CanOpenDocuments => CurrentAccount && documents.CanAttach;
    private bool CanReadLocal => HasCurrentTrip && DayMapMarker.CanRead(sessions)
        && ActiveTrip?.AccessState is not (TrialAccessState.Revoked or TrialAccessState.Expired)
        && (Curated || ActiveTrip?.AccessState != TrialAccessState.NoAccess);
    public bool CanPrepareTrip => CanReadLocal && !sessions.IsFreeMapPreview;
    public string LocalSaveStatus => Resource(!CanReadLocal ? "RevAccountUnavailable" : _savedStatusKey);
    public string UnlockSummary => sessions.RequiresLocalUnlock ? UnlockMethodLabel : string.Empty;
    public string Language => Resource(LocalizationResourceManager.Instance.CurrentCulture.TwoLetterISOLanguageName == "es"
        ? "RevAccountSpanish" : "RevAccountEnglish");
    public string TripNote => Resource(Curated ? "RevAccountOrganized" : "RevAccountPersonal");
    public string PassStatus
    {
        get
        {
            if (!CurrentAccount) return "";
            if (!sessions.HasKnownValidAccess) return Resource("AccountAccessExpired");
            var state = ActiveTrip?.AccessState;
            if (state is TrialAccessState.Revoked or TrialAccessState.Expired or TrialAccessState.PurchasePending
                || !Curated && state == TrialAccessState.NoAccess)
                return Resource($"AccountAccess{state}");
            if (sessions.IsFreeMapPreview) return "Free";
            if (sessions.AccessMode == SessionAccessMode.BuilderReadOnly) return Resource("AccountAccessReadOnly");
            return HasCurrentTrip ? Resource(Curated ? "RevAccountIncluded" : "RevAccountActive") : "";
        }
    }

    public string TripTitle
    {
        get
        {
            if (!HasCurrentTrip) return "";
            var saved = CanReadLocal ? _localTrip : null;
            var name = LocalizationResourceManager.Instance.DestinationLabel(saved?.Destination ?? sessions.CurrentDestinationName);
            if (name.Length == 0) name = Resource("RevTrip");
            if ((saved?.Start ?? ActiveTrip?.StartsOn) is not { } start
                || (saved?.End ?? ActiveTrip?.EndsOn) is not { } end) return name;
            var culture = LocalizationResourceManager.Instance.CurrentCulture;
            var year = start.Year != end.Year;
            string Format(DateOnly day, bool abbreviated = false) =>
                day.ToString(abbreviated ? "dd" : year ? "d MMM yyyy" : "d MMM", culture).TrimStart('0').TrimEnd('.');
            var dates = start == end ? Format(start) : string.Format(culture, Resource("RevAccountDates"),
                Format(start, !year && start.Month == end.Month), Format(end));
            return $"{name}, {dates}";
        }
    }

    public void RefreshAccess()
    {
        if (_languageChoice?.IsCurrent(default) == false) CancelLanguage();
        var owner = (sessions.CurrentUserId, sessions.CurrentTripId);
        if (_owner != owner || !sessions.HasSession)
        {
            _owner = owner;
            _localRead++;
            _accountTrips = null;
            _localTrip = null;
            _savedStatusKey = "RevAccountChecking";
            Email = "";
            EmailVerified = sessions.EmailVerified;
            ErrorMessage = StatusMessage = null;
            RefreshConsent();
        }
        if (!CanReadLocal) _localTrip = null;
        NotifyUnlockMethod();
        RebuildTrips();
    }

    private void RebuildTrips()
    {
        var trips = new List<AccountTripItem>();
        foreach (var trip in _accountTrips ?? [])
        {
            var item = AccountTripItem.From(trip, _owner.Trip == trip.TripId);
            // Organized trips don't require a self-service purchase grant.
            if (item.IsCurrent && Curated && trip.AccessState == TrialAccessState.NoAccess)
                item = item with { AccessLabel = PassStatus };
            // Sync can take away editing while the previous account response is still on screen.
            if (item.IsCurrent && trip.AccessState == TrialAccessState.Paid &&
                (!sessions.HasKnownValidAccess || sessions.AccessMode == SessionAccessMode.BuilderReadOnly))
                item = item with { AccessLabel = PassStatus, ExpiryLabel = "" };
            trips.Add(item);
        }
        Trips = trips;
        OnPropertyChanged(nameof(Trips));
        OnPropertyChanged(nameof(HasTrips));
        NotifyTrip();
    }

    private void NotifyTrip()
    {
        OnPropertyChanged(nameof(HasNoTrips));
        OnPropertyChanged(nameof(HasCurrentTrip));
        OnPropertyChanged(nameof(TripTitle));
        OnPropertyChanged(nameof(TripNote));
        OnPropertyChanged(nameof(PassStatus));
        OnPropertyChanged(nameof(CanOpenDocuments));
        OnPropertyChanged(nameof(CanPrepareTrip));
        OnPropertyChanged(nameof(LocalSaveStatus));
    }

    internal async Task RefreshSavedTripAsync(MobileBootstrapStore bootstrap, OfflineTripPreparationService offline,
        MobileSyncStateStore sync, CancellationToken ct = default)
    {
        var request = ++_localRead;
        var context = new AccountContext(sessions);
        if (!CanReadLocal || context.TripId is not { } tripId) return;
        var paid = CanPrepareTrip;
        bool Current() => request == _localRead && context.IsCurrent(ct) && CanReadLocal && CanPrepareTrip == paid;
        try
        {
            var snapshot = (await bootstrap.GetCachedAsync(cancellationToken: ct))?.Value;
            if (!Current()) return;
            var trip = snapshot?.Entitlements.UserId == context.UserId && snapshot?.Schedule?.TripId == tripId
                ? snapshot.Schedule : null;
            var manifest = paid ? await offline.GetAsync(ct) : null;
            if (!Current()) return;
            var versions = await sync.GetCachedStateAsync(ct);
            if (!Current()) return;
            if (versions?.TripId != tripId || versions.AccessExpiresAtUtc <= DateTimeOffset.UtcNow) versions = null;
            _localTrip = trip is null ? null : (trip.DestinationName, trip.StartsOn, trip.EndsOn);
            _savedStatusKey = trip is null ? "RevAccountMissing"
                : versions is not null && versions.ItineraryVersion != trip.Revision ? "OfflineUpdate"
                : manifest is { IsComplete: false } ? "RevAccountPartial"
                : manifest?.HasUpdate(trip.Revision, versions?.CatalogVersion,
                    sessions.HasCuratedDocs ? versions?.DocumentsVersion : null) == true ? "OfflineUpdate"
                : versions is null || paid && manifest is null ? "RevAccountSaved"
                : "RevAccountCurrent";
            NotifyTrip();
        }
        catch (OperationCanceledException) when (!Current()) { }
        catch (Exception ex)
        {
            if (!Current()) return;
            _savedStatusKey = "RevAccountUnavailable";
            OnPropertyChanged(nameof(LocalSaveStatus));
            ClientDiagnostics.Record("account_local_status_failed", exception: ex);
        }
    }

    [RelayCommand]
    private Task OpenPassAsync() => CurrentAccount
        ? PaywallNavigation.OpenAsync(PaywallEntryPoint.ExplicitUpgrade) : Task.CompletedTask;

    [RelayCommand]
    private Task OpenDocumentsAsync() => CanOpenDocuments ? Shell.Current.GoToAsync(nameof(DocsPage)) : Task.CompletedTask;

    [RelayCommand]
    private Task SignOutAsync() => CurrentAccount && Shell.Current is AppShell shell
        ? shell.SignOutAsync() : Task.CompletedTask;

    private AccountContext? _languageChoice;
    public bool ChoosingLanguage => _languageChoice is not null;

    [RelayCommand]
    private void ChooseLanguage()
    {
        if (!CurrentAccount) return;
        _languageChoice = ChoosingLanguage ? null : new AccountContext(sessions);
        OnPropertyChanged(nameof(ChoosingLanguage));
    }

    public void CancelLanguage()
    {
        if (!ChoosingLanguage) return;
        _languageChoice = null;
        OnPropertyChanged(nameof(ChoosingLanguage));
    }

    [RelayCommand]
    private void ApplyLanguage(string? language)
    {
        var context = _languageChoice;
        CancelLanguage();
        if (!CurrentAccount || context?.IsCurrent(default) != true || language is not ("es" or "en-US")) return;
        var resources = LocalizationResourceManager.Instance;
        if (resources.CurrentCulture.Name == language) return;
        // The inline picker avoids refreshing the iOS tab bar while an action sheet is dismissing.
        resources.SetCulture(language);
        RefreshLabels();
    }

    public void RefreshLabels()
    {
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(EmailActionLabel));
        OnPropertyChanged(nameof(Language));
        NotifyUnlockMethod();
        RefreshAppearance();
        RebuildTrips();
    }

    public bool Automatic => TripAppearance.Mode == TripAppearanceMode.Automatic;
    public bool Day => TripAppearance.Mode == TripAppearanceMode.Day;
    public bool Night => TripAppearance.Mode == TripAppearanceMode.Night;

    [RelayCommand]
    private void SelectAppearance(string? mode)
    {
        if (!CurrentAccount || !Enum.TryParse<TripAppearanceMode>(mode, out var selected) || !Enum.IsDefined(selected)) return;
        TripAppearance.Mode = selected;
        RefreshAppearance();
    }

    private void RefreshAppearance()
    {
        OnPropertyChanged(nameof(Automatic));
        OnPropertyChanged(nameof(Day));
        OnPropertyChanged(nameof(Night));
    }
}
