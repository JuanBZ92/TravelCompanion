using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed record FreeMapCityOption(FreeMapCityDto City, bool IsCurrent, string CountText)
{
    public string Name => City.Name;
    public bool HasCounts => CountText.Length != 0;
}

public sealed partial class FreeMapViewModel(
    AuthSessionService sessionService,
    FreeMapStore freeMapStore,
    OfflineSyncCoordinator syncCoordinator) : ViewModelBase, ISessionStateResettable
{
    private FreeMapCityDto? _selectedCity;
    private FreeMapPreviewDto? _preview;
    private FreeMapMarkerDto? _selectedMarker;
    private string? _loadedContext;
    private long _loadedGeneration;
    private long _loadingGeneration;
    private bool _visible;
    // No filter shows both types. The arrows stay within the selected access type.
    private FreeMapMarkerAccess? _filter;
    private IReadOnlyList<FreeMapMarkerDto> _freeMarkers = [];
    private IReadOnlyList<FreeMapMarkerDto> _passMarkers = [];
    private CancellationTokenSource? _openingAction;
    private IAsyncRelayCommand? _retryAction;
    private bool _isCityPickerOpen;
    private string? _offeredCity;
    private CancellationTokenSource? _pickerRead;
    private DateTimeOffset _lastRevalidation;
    private long _revalidatedGeneration = -1;
    private string? _revalidatedCity;
    private static string Text(string key) => LocalizationResourceManager.Instance[key];

    public ObservableCollection<FreeMapCityDto> Cities { get; } = [];
    public long CatalogEpoch { get; private set; }
    public IReadOnlyList<FreeMapCityOption> CityOptions { get; private set; } = [];
    public bool CanChangeCity => Cities.Count > 1;
    public bool ShowCityPickerAction => ShowMapSummary && CanChangeCity && Preview is { UnlockedCount: 0, LockedCount: > 0 };
    public string StayInCityText => string.Format(Text("KyotoFreeStay"), SelectedCity?.Name);
    public string CityPickerHelpText => string.Format(Text("KyotoFreePickHelp"), SelectedCity?.Name);
    public bool IsCityPickerOpen
    {
        get => _isCityPickerOpen;
        private set
        {
            if (!SetProperty(ref _isCityPickerOpen, value)) return;
            OnPropertyChanged(nameof(ShowMapSummary));
            OnPropertyChanged(nameof(ShowCityPickerAction));
        }
    }

    public FreeMapCityDto? SelectedCity
    {
        get => _selectedCity;
        set
        {
            if (value is null || !CurrentSession || !Cities.Contains(value) || _selectedCity?.Slug == value.Slug) return;
            CloseCityPicker();
            _offeredCity = null;
            ResetLoadState();
            Preview = null;
            SetProperty(ref _selectedCity, value);
            UpdateCityOptions();
            _ = LoadAsync();
        }
    }

    public FreeMapPreviewDto? Preview
    {
        get => _preview;
        private set
        {
            if (MapContentComparison.SamePreview(_preview, value)) return;
            var filter = _preview?.City.Slug == value?.City.Slug ? _filter : null;
            _preview = value;
            _freeMarkers = value?.Markers.Where(m => m.Access == FreeMapMarkerAccess.Unlocked).ToArray() ?? [];
            _passMarkers = value?.Markers.Where(m => m.Access == FreeMapMarkerAccess.Locked).ToArray() ?? [];
            ApplyFilter(filter);
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasPreview));
            OnPropertyChanged(nameof(ShowMapSummary));
            OnPropertyChanged(nameof(FreeCountText));
            OnPropertyChanged(nameof(PassCountText));
            FilterCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(HasMarkers));
            OnPropertyChanged(nameof(HasNoMarkers));
            OnPropertyChanged(nameof(HasContactUrl));
            OnPropertyChanged(nameof(LockedHelpText));
            OnPropertyChanged(nameof(ExploreFreeText));
            OnPropertyChanged(nameof(CanExploreFree));
            OnPropertyChanged(nameof(ShowCityPickerAction));
            UpdateCityOptions();
            if (value is not { UnlockedCount: 0, LockedCount: > 0 }) CloseCityPicker();
            else if (CanChangeCity && _offeredCity != value.City.Slug && !HasSelection)
            {
                _offeredCity = value.City.Slug;
                _ = OpenCityPickerAsync();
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
                if (_retryAction is not null) ErrorMessage = null;
                OnPropertyChanged(nameof(HasSelection));
                OnPropertyChanged(nameof(IsUnlockedSelection));
                OnPropertyChanged(nameof(IsLockedSelection));
                OnPropertyChanged(nameof(ShowMapSummary));
                OnPropertyChanged(nameof(ShowCityPickerAction));
                OnPropertyChanged(nameof(SelectedRecommendation));
                OnPropertyChanged(nameof(SelectedRecommendationType));
                OnPropertyChanged(nameof(SelectedSummaryText));
                OnPropertyChanged(nameof(SelectedDurationText));
                OnPropertyChanged(nameof(HasSelectedDuration));
                OnPropertyChanged(nameof(SelectedDescription));
                OnPropertyChanged(nameof(HasSelectedDescription));
                OnPropertyChanged(nameof(SelectedMarkerPosition));
                OnPropertyChanged(nameof(CanBrowseMarkers));
            }
        }
    }

    public bool HasPreview => Preview is not null;
    public bool HasSelection => SelectedMarker is not null;
    public IReadOnlyList<FreeMapMarkerDto> VisibleMarkers { get; private set; } = [];
    public bool IsFreeFilter => _filter == FreeMapMarkerAccess.Unlocked || (_freeMarkers.Count > 0 && _passMarkers.Count == 0);
    public bool IsPassFilter => _filter == FreeMapMarkerAccess.Locked || (_passMarkers.Count > 0 && _freeMarkers.Count == 0);
    public bool HasVisiblePassMarkers => _passMarkers.Count != 0 && !IsFreeFilter;
    private IReadOnlyList<FreeMapMarkerDto> BrowseMarkers => IsUnlockedSelection ? _freeMarkers : _passMarkers;
    public bool CanBrowseMarkers => HasSelection && BrowseMarkers.Count > 1;
    public bool IsUnlockedSelection => SelectedMarker?.Access == FreeMapMarkerAccess.Unlocked;
    public bool IsLockedSelection => SelectedMarker?.Access == FreeMapMarkerAccess.Locked;
    // Keep the header and its PIN switch available while cities load or fail.
    public bool ShowMapSummary => SelectedMarker is null && !IsCityPickerOpen;
    private Uri? ContactUri => Uri.TryCreate(Preview?.ContactUrl, UriKind.Absolute, out var uri)
        && uri.Scheme is "https" or "mailto" ? uri : null;
    public bool HasContactUrl => ContactUri is not null;
    public RecommendationDto? SelectedRecommendation => IsUnlockedSelection ? SelectedMarker?.Recommendation : null;
    public string SelectedRecommendationType => SelectedRecommendation is { } place
        ? Text(CategoryKey(place.RefinedType) ?? CategoryKey(place.Category) ?? "KyotoFreePlace") : string.Empty;
    public bool HasSelectedDuration => SelectedRecommendation?.SuggestedDurationMinutes > 0;
    public string SelectedDurationText => HasSelectedDuration
        ? string.Format(Text("AssistantFreeTimeMinutes"), SelectedRecommendation!.SuggestedDurationMinutes) : string.Empty;
    public string SelectedSummaryText => SelectedRecommendation is null ? string.Empty
        : string.Join("  ·  ", new[] { SelectedRecommendationType, SelectedDurationText, Text("KyotoFreeLabel") }
            .Where(item => !string.IsNullOrWhiteSpace(item)));
    public string SelectedDescription
    {
        get
        {
            if (SelectedRecommendation is not { } place) return string.Empty;
            // Catalog copy can be Spanish even in an English session. Compare
            // category identities before reserving space for the description.
            var category = CategoryKey(place.RefinedType) ?? CategoryKey(place.Category);
            var repeated = new[] { place.Title, place.Category, place.RefinedType, SelectedRecommendationType }
                .Select(CanonicalText).ToHashSet();
            return string.Join("\n\n", new[] { place.Description, place.ExtraDescription }
                .Where(text => !string.IsNullOrWhiteSpace(text)
                    && (category is null || CategoryKey(text) != category) && repeated.Add(CanonicalText(text)))
                .Select(text => text!.Trim()));
        }
    }
    public bool HasSelectedDescription => SelectedDescription.Length != 0;
    public string LockedHelpText => Preview?.UnlockedCount switch
    {
        1 => string.Format(Text("KyotoFreeLockedOne"), SelectedCity?.Name),
        > 1 => string.Format(Text("KyotoFreeLockedMany"), Preview.UnlockedCount, SelectedCity?.Name),
        _ => string.Format(Text("KyotoFreeOnlyPass"), SelectedCity?.Name)
    };
    public bool CanExploreFree => Preview?.UnlockedCount > 0 || Cities.Count > 1;
    public string ExploreFreeText => Preview?.UnlockedCount switch
    {
        1 => Text("KyotoFreeExploreOne"),
        > 1 => string.Format(Text("KyotoFreeExploreMany"), Preview.UnlockedCount),
        _ => Text("KyotoFreeChangeCity")
    };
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
            return index < 0 ? string.Empty : $"{index + 1} / {BrowseMarkers.Count}";
        }
    }

    private bool CurrentSession => _loadedContext == freeMapStore.ContextKey
        && sessionService.HasSession && sessionService.HasKnownValidAccess;
    private bool CurrentCatalog => CurrentSession && _loadedGeneration == freeMapStore.Generation;

    [RelayCommand]
    private Task LoadAsync() => LoadMapAsync(force: false);

    [RelayCommand]
    private Task RefreshAsync() => LoadMapAsync(force: true);

    private Task LoadMapAsync(bool force)
    {
        // A late appearance callback must not reload the Free map or sign out a
        // traveler who already switched to their paid trip.
        if (sessionService.HasSession && !sessionService.IsFreeMapPreview)
        {
            ResetForNewSession();
            return Task.CompletedTask;
        }
        if (!CurrentSession)
        {
            ResetForNewSession();
            _loadedContext = freeMapStore.ContextKey;
            _loadedGeneration = freeMapStore.Generation;
            sessionService.StateChanged += OnSessionChanged;
            freeMapStore.AccessDenied += OnCatalogDenied;
            freeMapStore.CatalogInvalidated += OnCatalogInvalidated;
        }
        _visible = true;
        if (IsBusy) return Task.CompletedTask;
        if (!force && CurrentCatalog && Preview is not null && !HasStatus && !HasError
            && Connectivity.Current.NetworkAccess != NetworkAccess.None && freeMapStore.HasFreshSnapshot(Preview.City.Slug))
            return Task.CompletedTask;
        _loadingGeneration = freeMapStore.Generation;
        IsRefreshing = force;
        return LoadAsync(ct => LoadCatalogAsync(force, ct));
    }

    private void OnCatalogInvalidated(long generation) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!_visible || !CurrentSession || CurrentCatalog || generation != freeMapStore.Generation
                || IsBusy && _loadingGeneration == generation) return;
            // Supersede an obsolete waiter even if its shared network request is still in flight.
            ResetLoadState();
            _ = LoadMapAsync(force: false);
        });

    private void OnSessionChanged(object? sender, EventArgs args) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_loadedContext is null || CurrentSession) return;
            ResetForNewSession();
            if (!sessionService.HasKnownValidAccess) ErrorMessage = Text("MapSessionRequired");
        });

    private void OnCatalogDenied(long version) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!CurrentSession || sessionService.ContextVersion != version || CurrentCatalog) return;
            ResetForNewSession();
            ErrorMessage = Text("KyotoFreeNoAccess");
        });

    public void SelectMarker(FreeMapMarkerDto marker)
    {
        // Ignore an old pin event after changing city, filter or catalog.
        if (CurrentCatalog && !IsCityPickerOpen && VisibleMarkers.FirstOrDefault(current => current == marker) is { } visible)
            SelectedMarker = visible;
    }

    private bool CanFilter(FreeMapMarkerAccess access) =>
        Preview?.Markers.Any(marker => marker.Access == access) == true;

    [RelayCommand(CanExecute = nameof(CanFilter))]
    private void Filter(FreeMapMarkerAccess access)
    {
        if (CurrentCatalog && CanFilter(access)) ApplyFilter(_filter == access ? null : access);
    }

    private void ApplyFilter(FreeMapMarkerAccess? access)
    {
        _filter = _freeMarkers.Count > 0 && _passMarkers.Count > 0 ? access : null;
        VisibleMarkers = _filter switch
        {
            FreeMapMarkerAccess.Unlocked => _freeMarkers,
            FreeMapMarkerAccess.Locked => _passMarkers,
            _ => Preview?.Markers ?? []
        };
        if (SelectedMarker is { } previous)
            SelectedMarker = VisibleMarkers.FirstOrDefault(marker =>
                marker.MarkerKey == previous.MarkerKey && marker.Access == previous.Access);
        OnPropertyChanged(nameof(VisibleMarkers));
        OnPropertyChanged(nameof(IsFreeFilter));
        OnPropertyChanged(nameof(IsPassFilter));
        OnPropertyChanged(nameof(SelectedMarkerPosition));
        OnPropertyChanged(nameof(CanBrowseMarkers));
    }

    private void UpdateCityOptions()
    {
        CityOptions = Cities.Select(city =>
        {
            var current = city.Slug == SelectedCity?.Slug;
            var totals = current && Preview is { } active
                ? (Free: active.UnlockedCount, Pass: active.LockedCount)
                : freeMapStore.KnownCounts(city.Slug);
            var counts = totals is { } pair
                ? string.Format(Text("MapFreeCount"), pair.Free) + " · " + string.Format(Text("MapPassCount"), pair.Pass)
                : string.Empty;
            return new FreeMapCityOption(city, current, counts);
        }).ToArray();
        OnPropertyChanged(nameof(CityOptions));
        OnPropertyChanged(nameof(CanChangeCity));
        OnPropertyChanged(nameof(StayInCityText));
        OnPropertyChanged(nameof(CityPickerHelpText));
    }

    [RelayCommand]
    private void ChooseCity(FreeMapCityDto? city)
    {
        if (city is null || !CurrentCatalog || !Cities.Contains(city)) return;
        CloseCityPicker();
        SelectedCity = city;
    }

    [RelayCommand]
    private async Task OpenCityPickerAsync()
    {
        if (!CurrentCatalog || !CanChangeCity || IsCityPickerOpen || Preview is not { UnlockedCount: 0, LockedCount: > 0 }) return;
        CloseSelection();
        IsCityPickerOpen = true;
        UpdateCityOptions();
        // The list is immediately usable, even if a disk lookup is slow or missing.
        // Never request a city's preview over the network until it is chosen.
        using var operation = _pickerRead = new CancellationTokenSource();
        try
        {
            var changed = false;
            foreach (var row in CityOptions.Where(option => !option.HasCounts))
            {
                if (!CurrentCatalog || operation.IsCancellationRequested) return;
                changed |= await freeMapStore.GetCachedCityAsync(row.City.Slug, operation.Token) is not null;
            }
            if (changed && CurrentCatalog && !operation.IsCancellationRequested) UpdateCityOptions();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ClientDiagnostics.Record("free_map_city_counts_failed", exception: ex); }
        finally { if (ReferenceEquals(_pickerRead, operation)) _pickerRead = null; }
    }

    [RelayCommand]
    private void CloseCityPicker()
    {
        _pickerRead?.Cancel();
        _pickerRead = null;
        IsCityPickerOpen = false;
    }

    [RelayCommand]
    private Task ExploreFreeAsync()
    {
        if (!CurrentCatalog || !IsLockedSelection) return Task.CompletedTask;
        if (!CanFilter(FreeMapMarkerAccess.Unlocked)) return OpenCityPickerAsync();
        ApplyFilter(FreeMapMarkerAccess.Unlocked);
        return Task.CompletedTask;
    }

    public bool TryCloseOverlay()
    {
        if (IsCityPickerOpen) CloseCityPicker();
        else if (HasSelection) CloseSelection();
        else return false;
        return true;
    }

    [RelayCommand]
    private Task AddSelectedToItineraryAsync() => OpenActionAsync(AddSelectedToItineraryCommand, () =>
        SelectedRecommendation is { } place
            ? MauiProgram.Services.GetRequiredService<MapViewModel>().AddFreePlaceAsync(place)
            : Task.CompletedTask);

    [RelayCommand]
    private void CloseSelection() => SelectedMarker = null;

    [RelayCommand]
    private void SelectPreviousMarker() => SelectAdjacentMarker(-1);

    [RelayCommand]
    private void SelectNextMarker() => SelectAdjacentMarker(1);

    [RelayCommand]
    private Task OpenSelectedMapAsync() => OpenActionAsync(OpenSelectedMapCommand, async () =>
    {
        if (SelectedRecommendation is { } place && !await GoogleMapsLauncher.OpenAsync(place))
            throw new InvalidOperationException();
    }, "MapOpenFailed");

    [RelayCommand]
    private Task ContactAsync() => OpenActionAsync(ContactCommand, async () =>
    {
        if (ContactUri is { } uri && !await Launcher.Default.OpenAsync(uri)) throw new InvalidOperationException();
    });

    [RelayCommand]
    private Task RedeemPassAsync() => OpenActionAsync(RedeemPassCommand, () => PaywallNavigation.OpenAsync(PaywallEntryPoint.Map));

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        // A catalog error or dismissal must never replay an earlier place action.
        if (e.PropertyName == nameof(ErrorMessage)) _retryAction = null;
        base.OnPropertyChanged(e);
    }

    [RelayCommand]
    private Task RetryAsync() => (_retryAction ?? RefreshCommand).ExecuteAsync(null);

    private async Task OpenActionAsync(IAsyncRelayCommand command, Func<Task> action, string error = "UxActionFailed")
    {
        if (_openingAction is not null || IsBusy && !CurrentCatalog) return;
        if (!CurrentCatalog)
        {
            if (_loadedContext is not null)
            {
                ResetForNewSession();
                ErrorMessage = Text(sessionService.HasKnownValidAccess ? "MapLoadError" : "MapSessionRequired");
            }
            return;
        }
        using var operation = _openingAction = new CancellationTokenSource();
        var version = sessionService.ContextVersion;
        var city = SelectedCity;
        var selected = SelectedMarker;
        bool StillSelected() => !operation.IsCancellationRequested && CurrentCatalog && version == sessionService.ContextVersion
            && city == SelectedCity && selected == SelectedMarker;
        try
        {
            ErrorMessage = null;
            await RequireTokenAsync(operation.Token);
            if (StillSelected()) await action();
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (StillSelected())
            {
                ErrorMessage = Text(error);
                _retryAction = command;
            }
        }
        finally { if (ReferenceEquals(_openingAction, operation)) _openingAction = null; }
    }

    public void ResetForNewSession()
    {
        CatalogEpoch++;
        _visible = false;
        sessionService.StateChanged -= OnSessionChanged;
        freeMapStore.AccessDenied -= OnCatalogDenied;
        freeMapStore.CatalogInvalidated -= OnCatalogInvalidated;
        _openingAction?.Cancel();
        _openingAction = null;
        CloseCityPicker();
        _offeredCity = null;
        _loadedContext = null;
        _lastRevalidation = default;
        _revalidatedGeneration = -1;
        _revalidatedCity = null;
        ResetLoadState();
        Cities.Clear();
        _selectedCity = null;
        OnPropertyChanged(nameof(SelectedCity));
        Preview = null;
        SelectedMarker = null;
        UpdateCityOptions();
        OnPropertyChanged(nameof(CatalogEpoch));
    }

    public void CancelCityLoad()
    {
        _visible = false;
        CancelLoading();
        _openingAction?.Cancel();
        _openingAction = null;
        IsBusy = false;
        IsRefreshing = false;
    }

    private async Task LoadCatalogAsync(bool force, CancellationToken ct)
    {
        var version = sessionService.ContextVersion;
        bool Active() => !ct.IsCancellationRequested && CurrentSession && version == sessionService.ContextVersion;
        async Task SyncAsync(string token)
        {
            await syncCoordinator.SynchronizeVersionsAsync(token, force, ct);
            // A successful quota refresh advances ContextVersion. Rebind only
            // the same authenticated Free session, never a new login or trip.
            if (!ct.IsCancellationRequested && CurrentSession && sessionService.IsTrial
                && sessionService.ContextVersion == version + 1 && await sessionService.GetTokenAsync() == token)
                version++;
        }
        try
        {
            var token = await RequireTokenAsync(ct);
            if (!Active()) return;
            if (force)
            {
                await SyncAsync(token);
                if (!Active()) return;
            }
            if (!CurrentCatalog || SelectedCity is null)
            {
                if (!await LoadCitiesAsync(token, ct) || !Active() || SelectedCity is null) return;
            }
            var slug = SelectedCity.Slug;
            if (!force)
            {
                var cached = await freeMapStore.GetCachedCityAsync(slug, ct);
                if (!Active() || !CurrentCatalog) return;
                if (cached is not null)
                {
                    Preview = cached.Value;
                    if (Connectivity.Current.NetworkAccess == NetworkAccess.None)
                    {
                        StatusMessage = string.Format(Text("MapOfflineSaved"), cached.SavedAt.ToLocalTime());
                        return;
                    }
                    if (freeMapStore.HasFreshSnapshot(slug)) return;
                    if (_revalidatedGeneration == freeMapStore.Generation && _revalidatedCity == slug
                        && DateTimeOffset.UtcNow - _lastRevalidation < TimeSpan.FromMinutes(5))
                    {
                        StatusMessage = string.Format(Text("MapOfflineSaved"), cached.SavedAt.ToLocalTime());
                        return;
                    }
                    _lastRevalidation = DateTimeOffset.UtcNow;
                    _revalidatedGeneration = freeMapStore.Generation;
                    _revalidatedCity = slug;
                    await SyncAsync(token);
                    if (!Active()) return;
                    if (!CurrentCatalog)
                    {
                        await LoadCitiesAsync(token, ct);
                        return;
                    }
                }
            }

            var remote = await freeMapStore.RefreshCityAsync(token, slug, ct);
            if (!Active() || !CurrentCatalog) return;
            if (remote is null) throw new InvalidOperationException(Text("MapCityUnavailable"));
            Preview = remote;
        }
        catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
        {
            if (ct.IsCancellationRequested || version != sessionService.ContextVersion) return;
            ResetForNewSession();
            ErrorMessage = Text(ex.StatusCode == System.Net.HttpStatusCode.Forbidden ? "KyotoFreeNoAccess" : "MapSessionRequired");
        }
        catch (OperationCanceledException) when (!Active()) { }
        catch (Exception) when (Active() && !CurrentCatalog)
        {
            // Never enable actions against a withdrawn snapshot after a failed reload.
            Preview = null;
            throw;
        }
        catch (Exception ex) when (Active() && CurrentCatalog && SelectedCity is not null
            && (IsConnectionError(ex) || ex is InvalidOperationException))
        {
            var cached = await freeMapStore.GetCachedCityAsync(SelectedCity.Slug, ct);
            if (!Active() || !CurrentCatalog) return;
            if (cached is null) throw;
            Preview = cached.Value;
            StatusMessage = string.Format(Text("MapOfflineSaved"), cached.SavedAt.ToLocalTime());
        }
    }

    // Returns true only when the caller still needs to load the city's preview.
    private async Task<bool> LoadCitiesAsync(string token, CancellationToken ct)
    {
        var version = sessionService.ContextVersion;
        var slug = SelectedCity?.Slug;
        var generation = _loadingGeneration = freeMapStore.Generation;
        bool Active() => !ct.IsCancellationRequested && CurrentSession && version == sessionService.ContextVersion
            && generation == freeMapStore.Generation;
        var cached = await freeMapStore.GetCachedCitiesAsync(ct);
        if (!Active()) return false;
        var cities = UsableCities(cached?.Value);
        if (cities.Length == 0)
        {
            var remote = await freeMapStore.RefreshCitiesAsync(token, ct);
            if (!Active()) return false;
            if (remote is null) throw new InvalidOperationException(Text("MapLoadError"));
            cities = UsableCities(remote);
        }
        if (cities.Length == 0) throw new InvalidOperationException(Text("MapNoCities"));

        var ordered = cities.OrderBy(city => city.SortOrder).ThenBy(city => city.Name).ToArray();
        var selected = ordered.FirstOrDefault(city => city.Slug == slug) ?? ordered[0];
        FreeMapPreviewDto? replacement = null;
        if (_loadedGeneration != generation)
        {
            // Publish the new list and authorized preview together. Preview reconciles
            // the old filter and selected key only when the same city still offers them.
            replacement = await freeMapStore.RefreshCityAsync(token, selected.Slug, ct);
            if (!Active()) return false;
            if (replacement is null) throw new InvalidOperationException(Text("MapCityUnavailable"));
        }
        Cities.Clear();
        foreach (var city in ordered) Cities.Add(city);
        _selectedCity = selected;
        _loadedGeneration = generation;
        if (replacement is not null) Preview = replacement;
        OnPropertyChanged(nameof(SelectedCity));
        UpdateCityOptions();
        return replacement is null;
    }

    private static FreeMapCityDto[] UsableCities(IReadOnlyList<FreeMapCityDto>? cities) =>
        cities?.Where(city => !string.IsNullOrWhiteSpace(city?.Slug) && !string.IsNullOrWhiteSpace(city.Name))
            .DistinctBy(city => city.Slug).ToArray() ?? [];

    private async Task<string> RequireTokenAsync(CancellationToken ct)
    {
        var version = sessionService.ContextVersion;
        ct.ThrowIfCancellationRequested();
        var token = sessionService.HasKnownValidAccess ? await sessionService.GetTokenAsync() : null;
        ct.ThrowIfCancellationRequested();
        if (version != sessionService.ContextVersion) throw new OperationCanceledException();
        if (!string.IsNullOrWhiteSpace(token) && CurrentSession) return token;

        sessionService.Clear();
        await Shell.Current.GoToAsync("//login");
        throw new OperationCanceledException();
    }

    private void SelectAdjacentMarker(int offset)
    {
        if (!CanBrowseMarkers) return;
        var current = FindSelectedMarkerIndex();
        if (current >= 0)
            SelectMarker(BrowseMarkers[(current + offset + BrowseMarkers.Count) % BrowseMarkers.Count]);
    }

    private int FindSelectedMarkerIndex()
    {
        for (var index = 0; index < BrowseMarkers.Count; index++)
            if (BrowseMarkers[index].MarkerKey == SelectedMarker?.MarkerKey) return index;
        return -1;
    }

    private static string CanonicalText(string? value) =>
        CatalogSearch.Normalize(value?.Trim().TrimEnd('.', '!', '…') ?? string.Empty);

    private static string? CategoryKey(string? category) => CanonicalText(category) switch
    {
        "temple" or "templo" or "temples" => "KyotoFreeTemple",
        "shrine" or "santuario" => "KyotoFreeShrine",
        "museum" or "museo" => "KyotoFreeMuseum",
        "garden" or "jardin" => "KyotoFreeGarden",
        "park" or "parque" => "KyotoFreePark",
        "cafe" or "cafeteria" or "coffee" => "KyotoFreeCafe",
        "restaurant" or "restaurante" => "KyotoFreeRestaurant",
        "market" or "mercado" => "KyotoFreeMarket",
        "walk" or "paseo" => "KyotoFreeWalk",
        "viewpoint" or "mirador" => "KyotoFreeViewpoint",
        "attraction" or "atraccion" or "sightseeing" => "KyotoFreeAttraction",
        "history" or "historia" => "KyotoFreeHistory",
        "district" or "neighborhood" or "barrio" => "KyotoFreeDistrict",
        "culture" or "cultura" => "AssistantGuidedCulture",
        "food" or "comida" or "gastronomia" => "AssistantGuidedFood",
        "nature" or "naturaleza" => "AssistantGuidedNature",
        "shopping" or "compras" => "AssistantGuidedShopping",
        "nightlife" or "vida nocturna" => "AssistantGuidedNightlife",
        _ => null
    };
}
