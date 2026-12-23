using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class FreeMapViewModel(
    AuthSessionService sessionService,
    FreeMapStore freeMapStore,
    OfflineSyncCoordinator syncCoordinator) : ViewModelBase, ISessionStateResettable
{
    private FreeMapCityDto? _selectedCity;
    private FreeMapPreviewDto? _preview;
    private FreeMapMarkerDto? _selectedMarker;
    private string? _loadedContext;
    private DateTimeOffset _lastRevalidation;
    private long _revalidatedGeneration = -1;
    private string? _revalidatedCity;
    private static string Text(string key) => LocalizationResourceManager.Instance[key];

    public ObservableCollection<FreeMapCityDto> Cities { get; } = [];
    // The cover page only needs the public counts. Defer the preview until a city is chosen.
    internal Task LoadCityIndexAsync(bool refresh)
    {
        if (_loadedContext != freeMapStore.ContextKey)
        {
            ResetForNewSession();
            _loadedContext = freeMapStore.ContextKey;
        }
        return LoadAsync(async ct =>
        {
            var context = freeMapStore.ContextKey;
            var cached = await freeMapStore.GetCachedCitiesAsync(ct);
            if (context != freeMapStore.ContextKey || ct.IsCancellationRequested) return;
            var cities = UsableCities(cached?.Value);
            if (cities.Length > 0) ApplyCities(cities, SelectedCity?.Slug);
            if (refresh || cities.Length == 0 || cities.Any(c => c.PlaceCount is null)
                || cached is not null && DateTimeOffset.UtcNow - cached.SavedAt > TimeSpan.FromMinutes(5))
                await RefreshCitiesAsync(ct);
            if (!ct.IsCancellationRequested && context == freeMapStore.ContextKey && Cities.Count == 0)
                throw new InvalidOperationException(Text("MapNoCities"));
        });
    }

    internal void ExploreCity(FreeMapCityDto city)
    {
        if (_loadedContext != freeMapStore.ContextKey || !Cities.Contains(city)) return;
        if (SelectedCity != city) SelectedCity = city;
        else if (Preview?.City.Slug != city.Slug || !freeMapStore.HasFreshSnapshot(city.Slug))
            _ = LoadSelectedCityAsync(city);
    }

    internal async Task RefreshCitiesAsync(CancellationToken cancellationToken)
    {
        var context = freeMapStore.ContextKey;
        var token = await RequireTokenAsync(cancellationToken);
        var remote = await freeMapStore.RefreshCitiesAsync(token, cancellationToken);
        if (context != freeMapStore.ContextKey || cancellationToken.IsCancellationRequested) return;
        if (remote is null)
        {
            if (Cities.Count == 0) throw new InvalidOperationException(Text("MapLoadError"));
            return;
        }
        var cities = UsableCities(remote);
        if (cities.SequenceEqual(Cities)) return;
        if (Preview is not null && !cities.Any(city => city.Slug == Preview.City.Slug)) Preview = null;
        ApplyCities(cities, SelectedCity?.Slug);
    }

    public FreeMapCityDto? SelectedCity
    {
        get => _selectedCity;
        set
        {
            if (SetProperty(ref _selectedCity, value) && value is not null)
            {
                _ = LoadSelectedCityAsync(value);
            }
        }
    }

    public FreeMapPreviewDto? Preview
    {
        get => _preview;
        private set
        {
            if (MapContentComparison.SamePreview(_preview, value)) return;
            var selectedKey = _selectedMarker?.MarkerKey;
            if (SetProperty(ref _preview, value))
            {
                OnPropertyChanged(nameof(HasPreview));
                OnPropertyChanged(nameof(ShowMapSummary));
                OnPropertyChanged(nameof(FreeCountText));
                OnPropertyChanged(nameof(PassCountText));
                SelectFirstMarkerCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(HasMarkers));
                OnPropertyChanged(nameof(HasNoMarkers));
                OnPropertyChanged(nameof(HasContactUrl));
                OnPropertyChanged(nameof(ShowPinOnlyAction));
                SelectedMarker = value?.Markers.FirstOrDefault(marker => marker.MarkerKey == selectedKey);
            }
        }
    }

    public FreeMapMarkerDto? SelectedMarker
    {
        get => _selectedMarker;
        private set
        {
            if (SetProperty(ref _selectedMarker, value))
            {
                OnPropertyChanged(nameof(HasSelection));
                OnPropertyChanged(nameof(IsUnlockedSelection));
                OnPropertyChanged(nameof(IsLockedSelection));
                OnPropertyChanged(nameof(ShowMapSummary));
                OnPropertyChanged(nameof(SelectedRecommendation));
                OnPropertyChanged(nameof(SelectedRecommendationType));
                OnPropertyChanged(nameof(SelectedTagsText));
                OnPropertyChanged(nameof(SelectedLocationText));
                OnPropertyChanged(nameof(SelectedMetadataText));
                OnPropertyChanged(nameof(SelectedMarkerPosition));
                OnPropertyChanged(nameof(CanBrowseMarkers));
            }
        }
    }

    public bool HasPreview => Preview is not null;
    public bool HasSelection => SelectedMarker is not null;
    public bool CanBrowseMarkers => SelectedMarker is not null && Preview?.Markers.Count > 1;
    public bool IsUnlockedSelection => SelectedMarker?.Access == FreeMapMarkerAccess.Unlocked;
    public bool IsLockedSelection => SelectedMarker?.Access == FreeMapMarkerAccess.Locked;
    // Keep the header and its PIN switch available while cities load or fail.
    public bool ShowMapSummary => SelectedMarker is null;
    public bool HasContactUrl => !string.IsNullOrWhiteSpace(Preview?.ContactUrl);
    public bool ShowPinOnlyAction => Preview is not null && !HasContactUrl;
    public RecommendationDto? SelectedRecommendation => IsUnlockedSelection ? SelectedMarker?.Recommendation : null;
    public string SelectedRecommendationType =>
        SelectedRecommendation?.RefinedType ?? SelectedRecommendation?.Category ?? string.Empty;
    public string SelectedTagsText => SelectedRecommendation is null
        ? string.Empty
        : string.Join(" · ", SelectedRecommendation.Tags);
    public string SelectedLocationText => SelectedRecommendation is null
        ? string.Empty
        : SelectedRecommendation.Rating.HasValue
            ? $"{SelectedRecommendation.Neighborhood} · {string.Format(Text("MapRating"), SelectedRecommendation.Rating)}"
            : SelectedRecommendation.Neighborhood;
    public string SelectedMetadataText => SelectedRecommendation is null
        ? string.Empty
        : $"{FormatPrice(SelectedRecommendation.PriceLevel)} · {SelectedRecommendation.SuggestedDurationMinutes} min · {string.Format(Text("MapDistanceFromCenter"), SelectedRecommendation.DistanceKm)}";
    public bool HasMarkers => Preview?.Markers.Count > 0;
    public bool HasNoMarkers => Preview is not null && !HasMarkers;
    public string FreeCountText => string.Format(Text("MapFreeCount"), Preview?.UnlockedCount ?? 0);
    public string PassCountText => string.Format(Text("MapPassCount"), Preview?.LockedCount ?? 0);
    public string SelectedMarkerPosition
    {
        get
        {
            if (SelectedMarker is null || Preview is null)
            {
                return string.Empty;
            }

            var index = FindSelectedMarkerIndex();
            return index < 0 ? string.Empty : $"{index + 1} / {Preview.Markers.Count}";
        }
    }

    [RelayCommand]
    private Task LoadAsync()
    {
        if (_loadedContext != freeMapStore.ContextKey)
        {
            ResetForNewSession();
            _loadedContext = freeMapStore.ContextKey;
        }
        if (Preview is not null)
        {
            if (freeMapStore.HasFreshSnapshot(Preview.City.Slug)) return Task.CompletedTask;
            return RevalidateAsync();
        }
        return LoadInitialThenRevalidateAsync();
    }

    private async Task LoadInitialThenRevalidateAsync()
    {
        await LoadAsync(LoadInitialAsync);
        if (Preview is not null && !freeMapStore.HasFreshSnapshot(Preview.City.Slug)) await RevalidateAsync();
    }

    private async Task RevalidateAsync()
    {
        if (_revalidatedGeneration == freeMapStore.Generation && _revalidatedCity == SelectedCity?.Slug
            && DateTimeOffset.UtcNow - _lastRevalidation < TimeSpan.FromMinutes(5)) return;
        _lastRevalidation = DateTimeOffset.UtcNow;
        _revalidatedGeneration = freeMapStore.Generation;
        _revalidatedCity = SelectedCity?.Slug;
        var contextVersion = sessionService.ContextVersion;
        try
        {
            var token = await RequireTokenAsync();
            await syncCoordinator.SynchronizeVersionsAsync(token, force: false);
            if (contextVersion != sessionService.ContextVersion) return;
            await RefreshSelectedCityAsync(token, CancellationToken.None, allowCacheFallback: true);
        }
        catch (Exception) { /* Keep the current map available when offline. */ }
    }

    [RelayCommand]
    private Task RefreshAsync()
    {
        IsRefreshing = true;
        return LoadAsync(async cancellationToken =>
        {
            var contextVersion = sessionService.ContextVersion;
            var token = await RequireTokenAsync(cancellationToken);
            await syncCoordinator.SynchronizeVersionsAsync(token, force: true, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (contextVersion != sessionService.ContextVersion) return;
            if (SelectedCity is null) await LoadInitialAsync(cancellationToken);
            else await RefreshSelectedCityAsync(token, cancellationToken, allowCacheFallback: true);
        });
    }

    public void SelectMarker(FreeMapMarkerDto marker)
    {
        // A native click can arrive after a marker was withdrawn or its access changed.
        if (_loadedContext != freeMapStore.ContextKey || !sessionService.HasSession || !sessionService.HasKnownValidAccess) return;
        if (Preview?.Markers.FirstOrDefault(current => current.MarkerKey == marker.MarkerKey) is { } current)
            SelectedMarker = current;
    }

    private bool CanSelectFirstMarker(FreeMapMarkerAccess access) =>
        Preview?.Markers.Any(marker => marker.Access == access) == true;

    [RelayCommand(CanExecute = nameof(CanSelectFirstMarker))]
    private void SelectFirstMarker(FreeMapMarkerAccess access)
    {
        if (Preview?.Markers.FirstOrDefault(marker => marker.Access == access) is { } marker)
            SelectMarker(marker);
    }

    [RelayCommand]
    private async Task MoreAccessOptionsAsync()
    {
        var context = sessionService.ContextVersion;
        var city = Preview?.City.Slug;
        var key = SelectedMarker?.MarkerKey;
        var choices = HasContactUrl ? new[] { Text("UxRequestAccess"), Text("UxHavePin") } : new[] { Text("UxHavePin") };
        var choice = await Shell.Current.DisplayActionSheetAsync(Text("UxMoreActions"), Text("CommonCancel"), null, choices);
        if (!sessionService.HasKnownValidAccess || context != sessionService.ContextVersion
            || city != Preview?.City.Slug || key != SelectedMarker?.MarkerKey) return;
        if (choice == Text("UxRequestAccess")) await ContactAsync();
        else if (choice == Text("UxHavePin")) await UseAnotherPinAsync();
    }

    [RelayCommand]
    private async Task AddSelectedToItineraryAsync()
    {
        if (!IsUnlockedSelection || SelectedRecommendation is not { } recommendation) return;
        await MauiProgram.Services.GetRequiredService<MapViewModel>()
            .AddToItineraryCommand.ExecuteAsync(recommendation);
    }

    [RelayCommand]
    private void CloseSelection() => SelectedMarker = null;

    [RelayCommand]
    private void SelectPreviousMarker() => SelectAdjacentMarker(-1);

    [RelayCommand]
    private void SelectNextMarker() => SelectAdjacentMarker(1);

    [RelayCommand]
    private async Task OpenSelectedMapAsync()
    {
        if (SelectedRecommendation is null)
        {
            return;
        }

        if (!await GoogleMapsLauncher.OpenAsync(SelectedRecommendation)) ErrorMessage = Text("MapOpenFailed");
    }

    [RelayCommand]
    private async Task ContactAsync()
    {
        if (Uri.TryCreate(Preview?.ContactUrl, UriKind.Absolute, out var uri))
        {
            await Launcher.Default.OpenAsync(uri);
        }
    }

    [RelayCommand]
    private Task UseAnotherPinAsync() => EndPreviewSessionAsync();

    [RelayCommand]
    private Task StartFreeBuilderAsync() => BuilderSetupNavigation.OpenAsync();

    [RelayCommand]
    private Task RedeemPassAsync() => PaywallNavigation.OpenAsync(TravelCompanion.Shared.Dtos.PaywallEntryPoint.Map);

    [RelayCommand]
    private Task LogoutAsync() => EndPreviewSessionAsync();

    public void ResetForNewSession()
    {
        _loadedContext = null;
        _lastRevalidation = default;
        _revalidatedGeneration = -1;
        _revalidatedCity = null;
        _cityLoad?.Cancel();
        _cityLoad?.Dispose();
        _cityLoad = null;
        ResetLoadState();
        Cities.Clear();
        _selectedCity = null;
        OnPropertyChanged(nameof(SelectedCity));
        Preview = null;
        SelectedMarker = null;
    }

    private async Task LoadInitialAsync(CancellationToken cancellationToken)
    {
        var context = freeMapStore.ContextKey;
        var token = await RequireTokenAsync(cancellationToken);
        var cachedCities = await freeMapStore.GetCachedCitiesAsync(cancellationToken);
        if (context != freeMapStore.ContextKey) return;
        var cities = UsableCities(cachedCities?.Value);
        if (cities.Length > 0)
        {
            ApplyCities(cities, SelectedCity?.Slug);
            await ApplyCachedSelectedCityAsync(cancellationToken);
            StatusMessage = null;
            return;
        }

        var remoteCities = await freeMapStore.RefreshCitiesAsync(token, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (context != freeMapStore.ContextKey) return;
        cities = UsableCities(remoteCities);
        if (cities.Length == 0) throw new InvalidOperationException(Text("MapNoCities"));

        ApplyCities(cities, SelectedCity?.Slug);
        await RefreshSelectedCityAsync(token, cancellationToken, allowCacheFallback: false);
        StatusMessage = null;
    }

    private static FreeMapCityDto[] UsableCities(IReadOnlyList<FreeMapCityDto>? cities) =>
        cities?.Where(city => !string.IsNullOrWhiteSpace(city?.Slug)).ToArray() ?? [];

    private CancellationTokenSource? _cityLoad;

    public void CancelCityLoad()
    {
        _cityLoad?.Cancel(); _cityLoad?.Dispose(); _cityLoad = null;
        IsBusy = false;
    }

    private async Task LoadSelectedCityAsync(FreeMapCityDto city)
    {
        var context = freeMapStore.ContextKey;
        _cityLoad?.Cancel();
        _cityLoad?.Dispose();
        var operation = _cityLoad = new CancellationTokenSource();
        var cancellationToken = operation.Token;
        IsBusy = true;
        Preview = null;
        ErrorMessage = null;
        try
        {
            var token = await RequireTokenAsync(cancellationToken);
            var cached = await freeMapStore.GetCachedCityAsync(city.Slug, cancellationToken);
            if (cancellationToken.IsCancellationRequested || SelectedCity?.Slug != city.Slug || context != freeMapStore.ContextKey) return;
            if (cached is not null)
            {
                Preview = cached.Value;
                StatusMessage = null;
                IsBusy = false;
                if (!freeMapStore.HasFreshSnapshot(city.Slug)) await RevalidateAsync();
                return;
            }

            var remote = await freeMapStore.RefreshCityAsync(token, city.Slug, cancellationToken);
            if (cancellationToken.IsCancellationRequested || SelectedCity?.Slug != city.Slug || context != freeMapStore.ContextKey) return;
            if (remote is null)
            {
                throw new InvalidOperationException(Text("MapCityUnavailable"));
            }

            Preview = remote;
            StatusMessage = null;
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (ReferenceEquals(_cityLoad, operation) && context == freeMapStore.ContextKey) ErrorMessage = Text("MapCityUnavailable");
        }
        finally
        {
            if (ReferenceEquals(_cityLoad, operation)) IsBusy = false;
        }
    }

    private async Task RefreshSelectedCityAsync(
        string token,
        CancellationToken cancellationToken,
        bool allowCacheFallback)
    {
        if (SelectedCity is null)
        {
            Preview = null;
            return;
        }

        var slug = SelectedCity.Slug;
        var context = freeMapStore.ContextKey;
        var remote = await freeMapStore.RefreshCityAsync(token, slug, cancellationToken);
        if (SelectedCity?.Slug != slug || context != freeMapStore.ContextKey) return;
        if (remote is not null)
        {
            Preview = remote;
            return;
        }

        if (allowCacheFallback)
        {
            var cached = await freeMapStore.GetCachedCityAsync(SelectedCity.Slug, cancellationToken);
            if (SelectedCity?.Slug != slug || context != freeMapStore.ContextKey) return;
            if (cached is not null)
            {
                Preview = cached.Value;
                return;
            }
        }

        throw new InvalidOperationException(Text("MapLoadError"));
    }

    private async Task ApplyCachedSelectedCityAsync(CancellationToken cancellationToken)
    {
        if (SelectedCity is null)
        {
            return;
        }

        var slug = SelectedCity.Slug;
        var context = freeMapStore.ContextKey;
        var cached = await freeMapStore.GetCachedCityAsync(slug, cancellationToken);
        if (SelectedCity?.Slug != slug || context != freeMapStore.ContextKey) return;
        if (cached is not null)
        {
            Preview = cached.Value;
        }
        else
        {
            var token = await RequireTokenAsync(cancellationToken);
            await RefreshSelectedCityAsync(token, cancellationToken, allowCacheFallback: false);
        }
    }

    private void ApplyCities(IReadOnlyList<FreeMapCityDto> cities, string? selectedSlug)
    {
        Cities.Clear();
        foreach (var city in cities.OrderBy(city => city.SortOrder).ThenBy(city => city.Name))
        {
            Cities.Add(city);
        }

        var selected = Cities.FirstOrDefault(city => city.Slug == selectedSlug) ?? Cities.FirstOrDefault();
        _selectedCity = selected;
        OnPropertyChanged(nameof(SelectedCity));
    }

    private async Task<string> RequireTokenAsync(CancellationToken cancellationToken = default)
    {
        var contextVersion = sessionService.ContextVersion;
        cancellationToken.ThrowIfCancellationRequested();
        if (!sessionService.HasKnownValidAccess)
        {
            sessionService.Clear();
            await Shell.Current.GoToAsync("//login");
            throw new OperationCanceledException();
        }
        var token = await sessionService.GetTokenAsync();
        cancellationToken.ThrowIfCancellationRequested();
        if (contextVersion != sessionService.ContextVersion || !sessionService.HasSession)
            throw new OperationCanceledException();
        if (!string.IsNullOrWhiteSpace(token) && sessionService.HasKnownValidAccess)
        {
            return token;
        }

        sessionService.Clear();
        await Shell.Current.GoToAsync("//login");
        throw new OperationCanceledException();
    }

    private async Task EndPreviewSessionAsync()
    {
        if (Shell.Current is AppShell shell) await shell.SignOutAsync();
    }

    private void SelectAdjacentMarker(int offset)
    {
        if (SelectedMarker is null || Preview?.Markers.Count is not > 1)
        {
            return;
        }

        var currentIndex = FindSelectedMarkerIndex();
        if (currentIndex < 0)
        {
            return;
        }

        var nextIndex = (currentIndex + offset + Preview.Markers.Count) % Preview.Markers.Count;
        SelectMarker(Preview.Markers[nextIndex]);
    }

    private int FindSelectedMarkerIndex()
    {
        if (SelectedMarker is null || Preview is null)
        {
            return -1;
        }

        for (var index = 0; index < Preview.Markers.Count; index++)
        {
            if (Preview.Markers[index].MarkerKey == SelectedMarker.MarkerKey)
            {
                return index;
            }
        }

        return -1;
    }

    private static string FormatPrice(string? priceLevel) => priceLevel?.Trim().ToLowerInvariant() switch
    {
        "free" => Text("AssistantFreeCost"),
        "low" => Text("AssistantLowCost"),
        "high" => Text("AssistantHighCost"),
        _ => Text("AssistantMediumCost")
    };
}
