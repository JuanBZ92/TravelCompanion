using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class RecommendationDetailViewModel(
    FavoritesService favoritesService,
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    MobileBootstrapStore bootstrap,
    FreeMapStore? freeMapStore = null,
    HttpClient? httpClient = null) : ViewModelBase, IQueryAttributable
{
    private sealed record Visit(Guid Id, Guid Destination, string Scope, string Catalog, long Denials,
        string? City, string? Marker, long? Generation);
    private Visit? _visit;
    internal DateOnly? VisitDate { get; private set; }
    internal DayGap? VisitGap { get; private set; }
    private CancellationTokenSource? _loading;
    private long _photoRevision;
    private bool _paused;
    private RecommendationDto? _recommendation;
    private bool _isFavorite;
    private bool _isLoadingDetail;
    private bool _detailUnavailable;
    private byte[]? _photo;

    public RecommendationDto? Recommendation
    {
        get => _recommendation;
        private set
        {
            if (!SetProperty(ref _recommendation, value)) return;
            IsFavorite = value is not null && favoritesService.IsFavorite(value.Id);
            RefreshLabels();
            OnPropertyChanged(nameof(IsUnlocked));
            OnPropertyChanged(nameof(ShowFavorite));
            OnPropertyChanged(nameof(ShowBlocked));
        }
    }

    public PlaceInformation? Information { get; private set; }
    public void RefreshLabels()
    {
        Information = Recommendation is { } place ? PlaceInformation.From(place) : null;
        OnPropertyChanged(nameof(Information));
        OnPropertyChanged(nameof(FavoriteButtonText));
        OnPropertyChanged(nameof(OfflineMessage));
    }

    public string OfflineMessage => Text(IsUnlocked ? "PlaceOffline" : "PlaceLoadFailed");
    public byte[]? Photo { get => _photo; private set => SetProperty(ref _photo, value); }
    public bool IsUnlocked => Recommendation is not null;
    public bool ShowFavorite => IsUnlocked && !IsLoadingDetail && Recommendation!.Id != Guid.Empty;
    public bool ShowBlocked => !IsUnlocked && !IsLoadingDetail && !DetailUnavailable;

    public bool DetailUnavailable
    {
        get => _detailUnavailable;
        private set { if (SetProperty(ref _detailUnavailable, value)) OnPropertyChanged(nameof(ShowBlocked)); }
    }

    public bool IsFavorite
    {
        get => _isFavorite;
        private set { if (SetProperty(ref _isFavorite, value)) OnPropertyChanged(nameof(FavoriteButtonText)); }
    }

    public string FavoriteButtonText => Text(IsFavorite ? "PlaceRemoveFavorite" : "PlaceAddFavorite");
    internal void RefreshFavorite() => IsFavorite = Recommendation is { } place && favoritesService.IsFavorite(place.Id);
    public bool IsLoadingDetail
    {
        get => _isLoadingDetail;
        private set
        {
            if (!SetProperty(ref _isLoadingDetail, value)) return;
            OnPropertyChanged(nameof(ShowFavorite));
            OnPropertyChanged(nameof(ShowBlocked));
        }
    }

    private static string Text(string key) => LocalizationResourceManager.Instance[key];

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        Block();
        _paused = false;
        ErrorMessage = null;
        if (!query.TryGetValue("Recommendation", out var value) || value is not RecommendationDto place
            || query.TryGetValue("IsUnlocked", out var allowed) && allowed is not true
            || !CanRead(place, DateTimeOffset.UtcNow)) return;

        string? city = null, marker = null;
        if (query.TryGetValue("FreeMarker", out var rawMarker))
        {
            if (rawMarker is not FreeMapMarkerDto { Access: FreeMapMarkerAccess.Unlocked, Recommendation: { } source } unlocked
                || source.Id != place.Id || source.DestinationId != place.DestinationId
                || !query.TryGetValue("FreeCity", out var rawCity) || rawCity is not string slug
                || string.IsNullOrWhiteSpace(slug) || freeMapStore is null) return;
            city = slug;
            marker = unlocked.MarkerKey;
        }

        var restricted = sessionService.CatalogCachePrefix.Length > 0;
        if (restricted && place.Id == Guid.Empty) return;
        if (query.TryGetValue("VisitDate", out var date) && date is DateOnly day)
        {
            VisitDate = day;
            if (query.TryGetValue("VisitGap", out var window) && window is DayGap gap
                && gap.Start < gap.End && DateOnly.FromDateTime(gap.Start) == day)
                VisitGap = gap;
        }
        _visit = new(place.Id, place.DestinationId, sessionService.SyncScope, sessionService.CatalogCachePrefix,
            sessionService.AccessDenials, city, marker, marker is null ? null : freeMapStore!.Generation);
        // A route argument alone cannot prove membership of the Free selection.
        // Never start a photo load with metadata supplied by navigation.
        if (!restricted && marker is null) Recommendation = place with { PhotoVersion = null };
        if (place.Id != Guid.Empty) _ = LoadAsync(_visit);
    }

    private bool HasAccess(DateTimeOffset now) =>
        sessionService.HasSession && sessionService.HasKnownValidAccess && !sessionService.MustChangePassword
        && (!sessionService.IsTrial
            || sessionService.TrialState is not (TrialAccessState.Expired or TrialAccessState.Revoked or TrialAccessState.NoAccess)
                && (sessionService.FreePolicy == FreeAccessPolicy.PersistentFree
                    || sessionService.TrialDraftExpiresAtUtc is not { } expiry || expiry > now));

    private bool CanRead(RecommendationDto place, DateTimeOffset now) => HasAccess(now)
        && CatalogAccess.Allows(CatalogAccess.Active(sessionService, bootstrap.CurrentEntitlements, now), place);

    private static RecommendationDto? FindMarker(Visit visit, FreeMapPreviewDto preview) =>
        preview.Markers.FirstOrDefault(m => m.MarkerKey == visit.Marker && m.Access == FreeMapMarkerAccess.Unlocked
            && m.Recommendation?.Id == visit.Id && m.Recommendation.DestinationId == visit.Destination)?.Recommendation;

    private bool Current(Visit visit) => ReferenceEquals(_visit, visit) && HasAccess(DateTimeOffset.UtcNow)
        && sessionService.SyncScope == visit.Scope && sessionService.CatalogCachePrefix == visit.Catalog
        && sessionService.AccessDenials == visit.Denials
        && (visit.Marker is null || visit.Generation == freeMapStore?.Generation
            && (freeMapStore!.CurrentPreview is not { } preview || preview.City.Slug != visit.City
                || FindMarker(visit, preview) is { } current && CanRead(current, DateTimeOffset.UtcNow)));

    public void CheckAccess() => CheckAccess(DateTimeOffset.UtcNow);

    internal void CheckAccess(DateTimeOffset now)
    {
        if (_visit is not { } visit) return;
        if (!Current(visit) || Recommendation is { } place && !CanRead(place, now))
        {
            Block();
            return;
        }
        if (!_paused && visit.Id != Guid.Empty && _photoRevision != sessionService.PlacePhotoVersion)
            _ = LoadAsync(visit);
    }

    public void Resume()
    {
        if (!_paused) return;
        _paused = false;
        if (_visit is { } visit && Current(visit) && visit.Id != Guid.Empty)
            _ = LoadAsync(visit);
        else CheckAccess();
    }

    public void Pause()
    {
        _paused = true;
        CancelLoad();
    }

    private void CancelLoad()
    {
        var old = _loading;
        _loading = null;
        old?.Cancel();
        Photo = null;
        IsLoadingDetail = false;
    }

    private void Block()
    {
        _visit = null;
        VisitDate = null;
        VisitGap = null;
        CancelLoad();
        DetailUnavailable = false;
        Recommendation = null;
    }

    [RelayCommand]
    private Task RetryDetailAsync() => _visit is { } visit && !_paused && Current(visit)
        ? LoadAsync(visit) : Task.CompletedTask;

    private async Task LoadAsync(Visit visit)
    {
        CancelLoad();
        using var operation = _loading = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = operation.Token;
        _photoRevision = sessionService.PlacePhotoVersion;
        bool Active() => ReferenceEquals(_loading, operation) && Current(visit)
            && _photoRevision == sessionService.PlacePhotoVersion;
        IsLoadingDetail = true;
        DetailUnavailable = false;
        ErrorMessage = null;
        try
        {
            if (visit.City is { } city)
            {
                var preview = await freeMapStore!.GetCachedCityAsync(city, ct);
                if (!Active()) return;
                if (preview?.Value.City.Slug != city || FindMarker(visit, preview.Value) is not { } cached
                    || !CanRead(cached, DateTimeOffset.UtcNow))
                {
                    Block();
                    return;
                }
                Recommendation = cached with { PhotoVersion = null };
            }
            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
            {
                DetailUnavailable = true;
                return;
            }

            var context = sessionService.ContextVersion;
            var token = await sessionService.GetTokenAsync().WaitAsync(ct);
            if (!Active()) return;
            if (string.IsNullOrWhiteSpace(token)) { DetailUnavailable = true; return; }
            var result = await apiClient.GetPlaceDetailResultAsync(token, visit.Id, ct);
            if (!Active()) return;
            if (result.Status is ApiCallStatus.NotFound or ApiCallStatus.Unauthorized or ApiCallStatus.Forbidden)
            {
                if (result.IsUnauthorized) sessionService.ExpireIfCurrent(context);
                Block();
                if (!result.IsUnauthorized && visit.City is { } deniedCity && visit.Generation is { } generation)
                    await freeMapStore!.InvalidateCityAsync(deniedCity, generation);
                return;
            }
            if (!result.IsSuccess || result.Value is not { } detail) { DetailUnavailable = true; return; }
            if (detail.Id != visit.Id || detail.DestinationId != visit.Destination || !CanRead(detail, DateTimeOffset.UtcNow))
            {
                Block();
                return;
            }
            if (detail.IsFavorite is bool saved && sessionService.CurrentUserId is { } user)
                await favoritesService.ObserveAsync(user, visit.Id, saved, context);
            if (!Active()) return;
            if (!CanRead(detail, DateTimeOffset.UtcNow)) { Block(); return; }
            Recommendation = detail;
            IsFavorite = favoritesService.IsFavorite(visit.Id);
            IsLoadingDetail = false;
            if (httpClient is null || detail.PhotoVersion is not { } version || version == Guid.Empty
                || !string.Equals(detail.Provider, "YUKU", StringComparison.OrdinalIgnoreCase)) return;

            var photo = await PlacePhoto.LoadAsync(httpClient, token, detail.Id, version, ct);
            if (!Active() || Recommendation?.PhotoVersion != version) return;
            if (!CanRead(detail, DateTimeOffset.UtcNow) || photo.Status is ApiCallStatus.Unauthorized or ApiCallStatus.Forbidden)
            {
                if (photo.IsUnauthorized) sessionService.ExpireIfCurrent(context);
                Block();
                return;
            }
            if (photo.IsSuccess) Photo = photo.Value;
        }
        catch (Exception ex)
        {
            if (!Active()) return;
            if (IsLoadingDetail) DetailUnavailable = true;
            if (!IsConnectionError(ex)) ClientDiagnostics.Record("place_detail_load_failed", exception: ex);
        }
        finally
        {
            if (ReferenceEquals(_loading, operation))
            {
                _loading = null;
                IsLoadingDetail = false;
                CheckAccess();
            }
        }
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        CheckAccess();
        if (_paused || !ShowFavorite || _visit is not { } visit || Recommendation is not { } place) return;
        await favoritesService.ToggleAsync(place.Id);
        if (Current(visit)) IsFavorite = favoritesService.IsFavorite(place.Id);
    }

    [RelayCommand]
    private async Task OpenMapsAsync()
    {
        CheckAccess();
        if (_paused || _visit is not { } visit || Recommendation is not { } place) return;
        bool opened;
        try { opened = await GoogleMapsLauncher.OpenDirectionsAsync(place); }
        catch (Exception) { opened = false; }
        if (!opened && Current(visit)) ErrorMessage = Text("MapOpenFailed");
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        CheckAccess();
        if (_paused || Recommendation is not { } place) return;
        await MauiProgram.Services.GetRequiredService<MapViewModel>().AddToItineraryCommand.ExecuteAsync(place);
    }
}
