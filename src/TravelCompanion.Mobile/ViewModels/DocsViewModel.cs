using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class DocsViewModel(
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    OfflineCacheService offlineCacheService,
    OfflineSyncCoordinator syncCoordinator,
    MobileSyncStateStore syncStateStore,
    TripDocumentStore documentStore,
    TripDocumentAttachmentService attachmentService,
    MobileBootstrapStore? bootstrapStore = null) : ViewModelBase, ISessionStateResettable
{
    [ObservableProperty]
    private string title = Text("BookingTitle");

    [ObservableProperty]
    private string subtitle = Text("LocalDocumentsNotice");

    [ObservableProperty]
    private string flightAirline = Text("UxFlightHeading");

    [ObservableProperty]
    private string flightPassenger = string.Empty;

    [ObservableProperty]
    private string? flightConfirmationCode;

    [ObservableProperty]
    private FlightJourneyItemViewModel? selectedJourney;

    public ObservableCollection<FlightJourneyItemViewModel> Journeys { get; } = [];
    public ObservableCollection<DocumentItemViewModel> HotelDocuments { get; } = [];
    public ObservableCollection<DocumentItemViewModel> OtherDocuments { get; } = [];
    public ObservableCollection<HotelItemViewModel> Hotels { get; } = [];

    public bool HasFlights => SelectedCategory is null && Journeys.Count > 0;
    public bool HasHotelDocuments => SelectedCategory is null && HotelDocuments.Count > 0;
    public bool HasOtherDocuments => SelectedCategory is null && OtherDocuments.Count > 0;
    public bool HasHotels => SelectedCategory is null && Hotels.Count > 0;
    public bool HasDocuments => DocumentGroups.Count > 0;
    public bool ShowEmptyState => HasLoaded && !IsBusy && !HasDocuments && !HasError;
    public bool IsOffline => Connectivity.Current.NetworkAccess != NetworkAccess.Internet;
    public string OfflineNotice => Text("DocsOfflineNotice");
    public string EmptyTitle => Text(SelectedCategory.HasValue ? "DocsCategoryEmptyTitle" : "BookingNoItems");
    public string EmptyBody => Text(SelectedCategory.HasValue ? "DocsCategoryEmptyBody" : "BookingNoItemsHint");
    protected override void OnLoadStateChanged() => OnPropertyChanged(nameof(ShowEmptyState));
    partial void OnSelectedJourneyChanged(FlightJourneyItemViewModel? value)
    {
        foreach (var journey in Journeys)
        {
            journey.IsSelected = ReferenceEquals(journey, value);
        }
        RebuildDocumentGroups();
    }

    [RelayCommand]
    public Task LoadAsync() => base.LoadAsync(LoadCoreAsync);

    private Task LoadCoreAsync(CancellationToken cancellationToken) => LoadCoreAsync(cancellationToken, forceRemote: false);

    private async Task LoadCoreAsync(CancellationToken cancellationToken, bool forceRemote)
    {
        if (!sessionService.HasSession)
        {
            sessionService.Clear();
            await Shell.Current.GoToAsync("//login");
            return;
        }
        var contextVersion = sessionService.ContextVersion;
        var userId = sessionService.CurrentUserId;
        var tripId = sessionService.CurrentTripId;
        OnPropertyChanged(nameof(IsOffline));
        Title = SelectedCategory is { } category ? CategoryName(category) : Text("BookingTitle");
        Subtitle = Text("LocalDocumentsNotice");
        if (_loadedVersion != contextVersion)
        {
            ClearBookingsAndIncluded();
            LocalDocumentGroups.Clear();
            _loadedVersion = contextVersion;
        }
        if (!sessionService.HasCuratedDocs || !sessionService.HasKnownValidAccess) ClearIncluded();
        await RefreshLocalDocumentsAsync(cancellationToken);
        if (!IsCurrentDocumentContext(contextVersion, userId, tripId)) return;
        await RefreshBookingsAsync(cancellationToken, fetchIfMissing: true);
        if (!IsCurrentDocumentContext(contextVersion, userId, tripId)) return;
        OnPropertyChanged(nameof(AddActionText));
        OnPropertyChanged(nameof(CanAttachDocument));
        OnPropertyChanged(nameof(ShowLocalNotice));
        if (SelectedCategory.HasValue || !sessionService.HasCuratedDocs || !sessionService.HasKnownValidAccess) return;
        var token = await sessionService.GetTokenAsync();
        if (!CanShowIncludedDocuments(contextVersion, userId, tripId)) return;
        if (string.IsNullOrWhiteSpace(token))
        {
            ErrorMessage = Text("UXAuditDocumentsSignIn");
            return;
        }

        try
        {
            var cacheKey = GetCacheKey(userId, tripId);
            var cached = await offlineCacheService.GetAsync<TravelDocsDto>(cacheKey, maxAge: null, cancellationToken);
            if (!CanShowIncludedDocuments(contextVersion, userId, tripId)) return;
            if (cached is not null && cached.Value.TripId == tripId)
            {
                ApplyDocs(cached.Value);
                await RefreshDocumentAvailabilityAsync(cancellationToken);
                if (!CanShowIncludedDocuments(contextVersion, userId, tripId)) return;
                MarkLastUpdated(cached.SavedAt);
                StatusMessage = null;
                var versions = await syncStateStore.GetCachedStateAsync(cancellationToken);
                if (!DocumentListPresentation.ShouldRequestIncludedDocuments(!IsOffline, forceRemote, true,
                    cached.Metadata?.DataVersion, versions?.DocumentsVersion))
                    return;
            }

            if (IsOffline)
            {
                if (cached?.Value.TripId != tripId && !HasFlights && !HasHotelDocuments && !HasOtherDocuments && !HasHotels)
                    ErrorMessage = Text("DocsOfflineMissing");
                return;
            }

            var result = await apiClient.GetTravelDocsResultAsync(token, cancellationToken);
            if (!CanShowIncludedDocuments(contextVersion, userId, tripId))
            {
                return;
            }
            if (result.IsUnauthorized)
            {
                sessionService.Clear();
                await Shell.Current.GoToAsync("//login");
                return;
            }
            if (result.Status == ApiCallStatus.Forbidden)
            {
                sessionService.DenyCuratedDocumentsIfCurrent(contextVersion);
                ClearBookingsAndIncluded();
                NotifySectionsChanged();
                await RefreshBookingsAsync(cancellationToken);
                ErrorMessage = Text("UXAuditDocumentsSignIn");
                return;
            }
            var docs = result.Value;
            if (docs is null || docs.TripId != tripId)
            {
                ErrorMessage = Text(DocumentListPresentation.FailureMessageKey(HasDocuments));
                StatusMessage = null;
            }
            else
            {
                var metadata = await syncStateStore.CreateCacheMetadataAsync(
                    "documents",
                    $"downloaded:{DateTimeOffset.UtcNow.UtcTicks}",
                    cancellationToken: cancellationToken);
                if (!CanShowIncludedDocuments(contextVersion, userId, tripId)) return;
                await documentStore.UpdateIncludedAsync(docs, metadata, cancellationToken);
                if (!CanShowIncludedDocuments(contextVersion, userId, tripId)) return;
                ApplyDocs(docs);
                await RefreshDocumentAvailabilityAsync(cancellationToken);
                await RefreshBookingsAsync(cancellationToken);
                if (!CanShowIncludedDocuments(contextVersion, userId, tripId)) return;
                MarkLastUpdated(DateTimeOffset.UtcNow);
                StatusMessage = null;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            if (!CanShowIncludedDocuments(contextVersion, userId, tripId)) return;
            // A failed refresh never turns available local/cached content into an empty state.
            ErrorMessage = Text(DocumentListPresentation.FailureMessageKey(HasDocuments));
            StatusMessage = null;
        }
    }

    private bool IsCurrentDocumentContext(long version, Guid? userId, Guid? tripId) =>
        sessionService.HasSession && version == sessionService.ContextVersion
        && userId == sessionService.CurrentUserId && tripId == sessionService.CurrentTripId;

    private bool CanShowIncludedDocuments(long version, Guid? userId, Guid? tripId) =>
        IsCurrentDocumentContext(version, userId, tripId) && !SelectedCategory.HasValue
        && sessionService.HasCuratedDocs && sessionService.HasKnownValidAccess;

    [RelayCommand]
    private Task RefreshAsync() => base.LoadAsync(async cancellationToken =>
    {
        var version = sessionService.ContextVersion;
        var token = await sessionService.GetTokenAsync();
        cancellationToken.ThrowIfCancellationRequested();
        if (version != sessionService.ContextVersion) return;
        if (!string.IsNullOrWhiteSpace(token) && !IsOffline)
        {
            try { await syncCoordinator.SynchronizeVersionsAsync(token, force: true, cancellationToken); }
            catch (OperationCanceledException) { throw; }
            catch { /* Document refresh has its own retained-content and retry state. */ }
        }
        if (version != sessionService.ContextVersion) return;
        await LoadCoreAsync(cancellationToken, forceRemote: true);
    });

    [RelayCommand]
    private void SelectJourney(FlightJourneyItemViewModel journey)
    {
        SelectedJourney = journey;
    }

    [RelayCommand]
    private static async Task CopyAsync(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            await Clipboard.SetTextAsync(value);
        }
    }

    public void ResetForNewSession()
    {
        _initialDate = null;
        ResetLoadState();
        _loadedVersion = null;
        SelectedCategory = null;
        LocalDocumentGroups.Clear();
        DocumentGroups.Clear();
        OnPropertyChanged(nameof(CanAttachDocument));
        OnPropertyChanged(nameof(ShowLocalNotice));
        ErrorMessage = null;
        StatusMessage = null;
        ClearBookingsAndIncluded();
        OnPropertyChanged(nameof(HasFlights));
        OnPropertyChanged(nameof(HasHotelDocuments));
        OnPropertyChanged(nameof(HasOtherDocuments));
        OnPropertyChanged(nameof(HasHotels));
        OnPropertyChanged(nameof(HasDocuments));
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    private void ApplyDocs(TravelDocsDto? docs)
    {
        Journeys.Clear();
        HotelDocuments.Clear();
        OtherDocuments.Clear();
        Hotels.Clear();

        if (docs is null)
        {
            ErrorMessage = Text("NoDocuments");
            NotifySectionsChanged();
            return;
        }

        Title = Text("BookingTitle");
        Subtitle = $"{docs.DestinationName} · {docs.StartsOn:dd/MM} - {docs.EndsOn:dd/MM}";
        FlightAirline = docs.Flights?.Airline ?? Text("UxFlightHeading");
        FlightPassenger = docs.Flights?.PassengerName ?? docs.TravelerName;
        FlightConfirmationCode = docs.Flights?.ConfirmationCode;

        foreach (var journey in docs.Flights?.Journeys ?? [])
        {
            Journeys.Add(new FlightJourneyItemViewModel(journey, SelectJourney));
        }

        SelectedJourney = Journeys.FirstOrDefault();

        foreach (var document in docs.HotelDocuments)
        {
            HotelDocuments.Add(new DocumentItemViewModel(document, apiClient.BaseAddress, documentStore, () => RefreshBookingsAsync(default)));
        }

        foreach (var document in docs.OtherDocuments)
        {
            OtherDocuments.Add(new DocumentItemViewModel(document, apiClient.BaseAddress, documentStore, () => RefreshBookingsAsync(default)));
        }

        foreach (var hotel in docs.Hotels)
        {
            Hotels.Add(new HotelItemViewModel(hotel));
        }

        NotifySectionsChanged();
    }

    private void NotifySectionsChanged()
    {
        RebuildDocumentGroups();
        OnPropertyChanged(nameof(HasFlights));
        OnPropertyChanged(nameof(HasHotelDocuments));
        OnPropertyChanged(nameof(HasOtherDocuments));
        OnPropertyChanged(nameof(HasHotels));
    }

    private static string GetCacheKey(Guid? userId, Guid? tripId)
    {
        return $"mobile-docs-{tripId?.ToString() ?? "trip-auto"}-{userId?.ToString() ?? "anonymous"}";
    }
}

public sealed partial class FlightJourneyItemViewModel : ObservableObject
{
    private readonly Action<FlightJourneyItemViewModel> _select;

    public FlightJourneyItemViewModel(FlightJourneyDto journey, Action<FlightJourneyItemViewModel> select)
    {
        _select = select;
        Id = journey.Id;
        Label = journey.Label.ToUpperInvariant();
        Route = journey.Route;
        Legs = journey.Legs
            .Select((leg, index) => new FlightLegItemViewModel(leg, index))
            .ToList();
        SelectCommand = new RelayCommand(() => _select(this));
    }

    [ObservableProperty]
    private bool isSelected;

    public string Id { get; }
    public string Label { get; }
    public string Route { get; }
    public IReadOnlyList<FlightLegItemViewModel> Legs { get; }
    public ICommand SelectCommand { get; }
}

public sealed class FlightLegItemViewModel(FlightLegDto leg, int index)
{
    public string FlightNumber => string.IsNullOrWhiteSpace(leg.FlightNumber)
        ? LocalizationResourceManager.Instance["UXAuditDocumentFlight"] : leg.FlightNumber;
    public string Duration => leg.Duration ?? string.Empty;
    public string DateLabel => leg.Date.ToString(
        LocalizationResourceManager.Instance.CurrentCulture.TwoLetterISOLanguageName == "es"
            ? "dddd · dd 'de' MMMM" : "dddd · MMMM d",
        LocalizationResourceManager.Instance.CurrentCulture);
    public string DepartTime => leg.DepartTime.ToString("HH\\:mm");
    public string ArriveTime => leg.ArriveTime?.ToString("HH\\:mm") ?? "--:--";
    public string From => leg.From;
    public string To => leg.To;
    public string? ConnectionNote => index == 0 ? null : leg.ConnectionNote;
    public bool HasConnectionNote => !string.IsNullOrWhiteSpace(ConnectionNote);
}

public sealed class DocumentItemViewModel : ObservableObject
{
    private readonly TravelDocumentDto _document;
    private readonly TripDocumentStore _store;
    private readonly long _contextVersion;
    private bool Current => _store.ContextVersion == _contextVersion && _store.CanReadIncluded;
    private string _availabilityKey = "RequiresConnection";
    public DocumentItemViewModel(TravelDocumentDto document, Uri? apiBaseAddress, TripDocumentStore store, Func<Task> changed)
    {
        _document = document; _store = store;
        _contextVersion = store.ContextVersion;
        Title = document.Title; Subtitle = document.Subtitle;
        FileUrl = Uri.TryCreate(document.FileUrl, UriKind.Absolute, out var uri) ? uri.ToString()
            : apiBaseAddress is null ? document.FileUrl : new Uri(apiBaseAddress, document.FileUrl).ToString();
        OpenCommand = new AsyncRelayCommand(async () =>
        {
            if (!Current) return;
            try
            {
                var local = (await store.ListAsync()).FirstOrDefault(item => item.SourceUrl == document.FileUrl);
                if (!Current) return;
                if (local is not null) await store.OpenAsync(local.Id);
                else if (Connectivity.Current.NetworkAccess == NetworkAccess.Internet
                    && Uri.TryCreate(FileUrl, UriKind.Absolute, out var target) && target.Scheme is "https" or "http")
                    await Launcher.OpenAsync(target);
                else throw new FileNotFoundException();
            }
            catch { if (Current) await Shell.Current.DisplayAlertAsync(Title, LocalizationResourceManager.Instance["DocumentUnavailable"], "OK"); }
        });
        DownloadCommand = new AsyncRelayCommand(async () =>
        {
            if (!Current) return;
            SetAvailability("BookingPending");
            try
            {
                if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet) throw new IOException();
                await store.DownloadAsync(document.FileUrl, document.Title);
                await RefreshAsync();
                if (Current) await changed();
            }
            catch
            {
                if (!Current) return;
                SetAvailability("BookingFailed");
                await Shell.Current.DisplayAlertAsync(Title, LocalizationResourceManager.Instance[
                    Connectivity.Current.NetworkAccess == NetworkAccess.Internet ? "DocumentError" : "RequiresConnection"], "OK");
            }
        });
    }
    public string Title { get; }
    public string Subtitle { get; }
    public string FileUrl { get; }
    public string Availability => LocalizationResourceManager.Instance[_availabilityKey];
    private void SetAvailability(string key) => SetProperty(ref _availabilityKey, key, nameof(Availability));
    internal void RefreshLabels()
    {
        OnPropertyChanged(nameof(Availability));
        OnPropertyChanged(nameof(DownloadText));
    }
    public string DownloadText => LocalizationResourceManager.Instance["DownloadDocument"];
    public ICommand OpenCommand { get; }
    public ICommand DownloadCommand { get; }
    public async Task RefreshAsync(CancellationToken ct = default)
    {
        if (!Current) return;
        var saved = await _store.IsDownloadedAsync(_document.FileUrl, ct);
        if (Current) SetAvailability(saved ? "OfflineReady" :
            Connectivity.Current.NetworkAccess == NetworkAccess.Internet ? "BookingPending" : "RequiresConnection");
    }
}

public sealed class HotelItemViewModel(TravelHotelDocDto hotel)
{
    public string City => hotel.City.ToUpperInvariant();
    public string Name => hotel.Name;
    public string DateRange => hotel.DateRange;
}
