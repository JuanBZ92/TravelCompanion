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
    TripDocumentAttachmentService attachmentService) : ViewModelBase, ISessionStateResettable
{
    [ObservableProperty]
    private string title = Text("TabDocs");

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
    private long? loadedVersion;

    public bool HasFlights => SelectedCategory is null && Journeys.Count > 0;
    public bool HasHotelDocuments => SelectedCategory is null && HotelDocuments.Count > 0;
    public bool HasOtherDocuments => SelectedCategory is null && OtherDocuments.Count > 0;
    public bool HasHotels => SelectedCategory is null && Hotels.Count > 0;
    public bool HasDocuments => DocumentGroups.Count > 0;
    public bool ShowEmptyState => HasLoaded && !IsBusy && !HasDocuments && !HasError;
    public bool IsOffline => Connectivity.Current.NetworkAccess != NetworkAccess.Internet;
    public string OfflineNotice => Text("DocsOfflineNotice");
    public string EmptyTitle => Text(SelectedCategory.HasValue ? "DocsCategoryEmptyTitle" : "DocsEmptyTitle");
    public string EmptyBody => Text(SelectedCategory.HasValue ? "DocsCategoryEmptyBody" : "DocsEmptyBody");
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
        CheckDocumentAccess();
        if (!sessionService.HasSession)
        {
            sessionService.Clear();
            await Shell.Current.GoToAsync("//login");
            return;
        }
        var contextVersion = sessionService.ContextVersion;
        loadedVersion = contextVersion;
        var userId = sessionService.CurrentUserId;
        var tripId = sessionService.CurrentTripId;
        OnPropertyChanged(nameof(IsOffline));
        Title = SelectedCategory is { } category ? CategoryName(category) : Text("TabDocs");
        Subtitle = Text("LocalDocumentsNotice");
        await RefreshLocalDocumentsAsync(cancellationToken);
        if (!IsCurrentDocumentContext(contextVersion, userId, tripId)) return;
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
            if (cached?.Value.TripId != tripId) cached = null;
            if (cached is not null)
            {
                ApplyDocs(cached.Value);
                await RefreshDocumentAvailabilityAsync(cancellationToken);
                if (!CanShowIncludedDocuments(contextVersion, userId, tripId)) return;
                MarkLastUpdated(cached.SavedAt);
                StatusMessage = null;
                var versions = await syncStateStore.GetCachedStateAsync(cancellationToken);
                if (!CanShowIncludedDocuments(contextVersion, userId, tripId)) return;
                if (!DocumentListPresentation.ShouldRequestIncludedDocuments(!IsOffline, forceRemote, true,
                    cached.Metadata?.DataVersion, versions?.DocumentsVersion))
                    return;
            }

            if (IsOffline)
            {
                if (cached is null && !HasFlights && !HasHotelDocuments && !HasOtherDocuments && !HasHotels)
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
            var docs = result.Value;
            if (docs is null || docs.TripId != tripId)
            {
                ErrorMessage = Text(DocumentListPresentation.FailureMessageKey(HasDocuments));
                StatusMessage = null;
            }
            else
            {
                ApplyDocs(docs);
                await RefreshDocumentAvailabilityAsync(cancellationToken);
                if (!CanShowIncludedDocuments(contextVersion, userId, tripId)) return;
                var metadata = await syncStateStore.CreateCacheMetadataAsync(
                    "documents",
                    $"downloaded:{DateTimeOffset.UtcNow.UtcTicks}",
                    cancellationToken: cancellationToken);
                if (!CanShowIncludedDocuments(contextVersion, userId, tripId)) return;
                await offlineCacheService.SaveAsync(cacheKey, docs, metadata, cancellationToken);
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

    internal void CheckDocumentAccess()
    {
        if (loadedVersion is null) return;
        if (!sessionService.HasSession || sessionService.ContextVersion != loadedVersion)
        {
            ResetForNewSession();
            return;
        }
        if (sessionService.HasCuratedDocs && sessionService.HasKnownValidAccess) return;
        if (Journeys.Count == 0 && HotelDocuments.Count == 0 && OtherDocuments.Count == 0
            && Hotels.Count == 0 && FlightPassenger.Length == 0 && FlightConfirmationCode is null) return;
        ClearIncludedDocuments();
        NotifySectionsChanged();
    }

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
        if (sessionService.HasCuratedDocs && Journeys.Contains(journey)) SelectedJourney = journey;
    }

    [RelayCommand]
    private async Task CopyAsync(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value) && value == FlightConfirmationCode && loadedVersion == sessionService.ContextVersion
            && sessionService.HasCuratedDocs && !SelectedCategory.HasValue)
        {
            await Clipboard.SetTextAsync(value);
        }
    }

    public void ResetForNewSession()
    {
        loadedVersion = null;
        HasLoaded = false;
        SelectedCategory = null;
        LocalDocumentGroups.Clear();
        DocumentGroups.Clear();
        OnPropertyChanged(nameof(CanAttachDocument));
        OnPropertyChanged(nameof(ShowLocalNotice));
        ErrorMessage = null;
        StatusMessage = null;
        ClearIncludedDocuments();
        NotifySectionsChanged();
    }

    private void ClearIncludedDocuments()
    {
        Subtitle = Text("LocalDocumentsNotice");
        FlightAirline = Text("UxFlightHeading");
        FlightPassenger = "";
        FlightConfirmationCode = null;
        Journeys.Clear();
        HotelDocuments.Clear();
        OtherDocuments.Clear();
        Hotels.Clear();
        SelectedJourney = null;
    }

    private void ApplyDocs(TravelDocsDto docs)
    {
        var version = sessionService.ContextVersion;
        var user = sessionService.CurrentUserId;
        bool CanOpen() => CanShowIncludedDocuments(version, user, docs.TripId);
        if (!CanOpen()) return;
        Journeys.Clear();
        HotelDocuments.Clear();
        OtherDocuments.Clear();
        Hotels.Clear();

        Title = Text("TabDocs");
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
            HotelDocuments.Add(new DocumentItemViewModel(document, apiClient.BaseAddress, documentStore, CanOpen));
        }

        foreach (var document in docs.OtherDocuments)
        {
            OtherDocuments.Add(new DocumentItemViewModel(document, apiClient.BaseAddress, documentStore, CanOpen));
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
    private string _availability = LocalizationResourceManager.Instance["RequiresConnection"];
    public DocumentItemViewModel(TravelDocumentDto document, Uri? apiBaseAddress, TripDocumentStore store, Func<bool> canOpen)
    {
        _document = document; _store = store;
        Title = document.Title; Subtitle = document.Subtitle;
        FileUrl = Uri.TryCreate(document.FileUrl, UriKind.Absolute, out var uri) ? uri.ToString()
            : apiBaseAddress is null ? document.FileUrl : new Uri(apiBaseAddress, document.FileUrl).ToString();
        OpenCommand = new AsyncRelayCommand(async () =>
        {
            if (!canOpen()) return;
            try
            {
                var local = (await store.ListAsync()).FirstOrDefault(item => item.SourceUrl == document.FileUrl);
                if (!canOpen()) return;
                if (local is not null) await store.OpenAsync(local.Id);
                else if (Connectivity.Current.NetworkAccess == NetworkAccess.Internet
                    && Uri.TryCreate(FileUrl, UriKind.Absolute, out var target) && target.Scheme is "https" or "http")
                    await Launcher.OpenAsync(target);
                else await Shell.Current.DisplayAlertAsync(Title, LocalizationResourceManager.Instance["DocumentUnavailable"], "OK");
            }
            catch { if (canOpen()) await Shell.Current.DisplayAlertAsync(Title, LocalizationResourceManager.Instance["DocumentUnavailable"], "OK"); }
        }, canOpen);
        DownloadCommand = new AsyncRelayCommand(async () =>
        {
            if (!canOpen()) return;
            try
            {
                await store.DownloadAsync(document.FileUrl, document.Title);
                if (canOpen()) await RefreshAsync();
            }
            catch { if (canOpen()) await Shell.Current.DisplayAlertAsync(Title, LocalizationResourceManager.Instance["DocumentError"], "OK"); }
        }, canOpen);
    }
    public string Title { get; }
    public string Subtitle { get; }
    public string FileUrl { get; }
    public string Availability { get => _availability; private set => SetProperty(ref _availability, value); }
    public string OpenDescription => string.Format(LocalizationResourceManager.Instance["OpenDocumentNamed"], Title);
    public string DownloadText => $"{LocalizationResourceManager.Instance["DownloadDocument"]} · {Title}";
    public ICommand OpenCommand { get; }
    public ICommand DownloadCommand { get; }
    public async Task RefreshAsync(CancellationToken ct = default) => Availability = LocalizationResourceManager.Instance[
        await _store.IsDownloadedAsync(_document.FileUrl, ct) ? "OfflineReady" : "RequiresConnection"];
}

public sealed class HotelItemViewModel(TravelHotelDocDto hotel)
{
    public string City => hotel.City.ToUpperInvariant();
    public string Name => hotel.Name;
    public string DateRange => hotel.DateRange;
}
