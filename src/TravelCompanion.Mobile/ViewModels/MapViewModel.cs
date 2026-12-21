using System.Diagnostics;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed record MapFilterOption(string Key, string Label, bool IsSelected);

public sealed partial class MapViewModel(
    AuthSessionService sessionService,
    MobileBootstrapStore bootstrapStore,
    PendingItineraryActionStore pendingStore,
    TravelCompanionApiClient apiClient,
    FavoritesService favorites,
    ILogger<MapViewModel> logger) : ViewModelBase, ISessionStateResettable
{
    private const int PageSize = 10;
    private const string FavoritesKey = "favorites";
    private const decimal TokyoStationLatitude = 35.681236m;
    private const decimal TokyoStationLongitude = 139.767125m;
    private readonly List<RecommendationDto> _allNearbyRecommendations = [];
    private readonly List<CatalogSearchEntry> _catalogSearchIndex = [];
    private IReadOnlySet<Guid> _favoriteIds = new HashSet<Guid>();
    private string _city = string.Empty;
    private string _category = string.Empty;
    private UserEntitlementsDto? _entitlements;
    private UserEntitlementsDto? _sourceEntitlements;
    private MobileBootstrapDto? _appliedBootstrap;
    private DateTimeOffset _lastAutomaticRefresh;
    private string? _loadedMapScope;
    private bool _couldSearchGoogle;
    private bool _couldEdit;
    private RecommendationDto? _selectedRecommendation;
    private int _currentPage = 1;
    private int _totalPages = 1;
    private int _totalItems;
    private bool _isSelectedRecommendationLoading;
    private IReadOnlyList<RecommendationDto> _visibleNearbyRecommendations = [];
    private string _searchText = string.Empty;
    private string? _activeSearchQuery;
    private readonly Dictionary<string, IReadOnlyList<RecommendationDto>> _externalSearchCache = new(StringComparer.Ordinal);
    private CancellationTokenSource? _searchCancellation;
    private CancellationTokenSource? _detailCancellation;
    private readonly Dictionary<string, RecommendationDto> _detailCache = new(StringComparer.Ordinal);
    private readonly HashSet<Guid> _unavailableIds = [];
    private static string Text(string key) => LocalizationResourceManager.Instance[key];

    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) CancelSearch(); }
    }
    public bool CanSearchGoogle => sessionService.HasSession && sessionService.HasKnownValidAccess
        && !sessionService.IsFreeMapPreview && _loadedMapScope == MapScope && sessionService.CanSearchGooglePlaces;

    public IReadOnlyList<RecommendationDto> VisibleNearbyRecommendations
    {
        get => _visibleNearbyRecommendations;
        private set => SetProperty(ref _visibleNearbyRecommendations, value);
    }

    public RecommendationDto? SelectedRecommendation
    {
        get => _selectedRecommendation;
        private set
        {
            var changedPlace = _selectedRecommendation?.SelectionKey != value?.SelectionKey;
            if (changedPlace) CancelDetails();
            if (SetProperty(ref _selectedRecommendation, value))
            {
                OnPropertyChanged(nameof(HasSelectedRecommendation));
                OnPropertyChanged(nameof(ShowRecommendationBrowser));
                OnPropertyChanged(nameof(SelectedRecommendationDescription));
                OnPropertyChanged(nameof(ShowSelectedRecommendationDescription));
                OnPropertyChanged(nameof(SelectedRecommendationPosition));
                OnPropertyChanged(nameof(SelectedRecommendationMeta));
                OnPropertyChanged(nameof(SelectedRecommendationType));
                OnPropertyChanged(nameof(ShowOpenDetail));
                OnPropertyChanged(nameof(IsSelectedFavorite));
                OnPropertyChanged(nameof(CanBrowseSelectedRecommendations));
                if (changedPlace && value is not null && value.Id != Guid.Empty && _detailCancellation is null
                    && !_detailCache.ContainsKey(value.SelectionKey) && sessionService.HasKnownValidAccess
                    && IsUnlocked(value) && Connectivity.Current.NetworkAccess == NetworkAccess.Internet)
                    _ = LoadSelectedRecommendationDetailAsync(value);
            }
        }
    }

    public IReadOnlyList<RecommendationDto> MapRecommendations { get; private set; } = [];
    public IReadOnlyList<MapFilterOption> CityFilters { get; private set; } = [];
    public IReadOnlyList<MapFilterOption> CategoryFilters { get; private set; } = [];
    public bool ShowFavoriteHint => _category == FavoritesKey;
    public string? FavoriteHint => ShowFavoriteHint ? Text("KyotoMapFavoriteHint") : null;
    public bool ShowOpenDetail => SelectedRecommendation is { Id: var id } && id != Guid.Empty;
    public bool IsSelectedFavorite => SelectedRecommendation is { } place && _favoriteIds.Contains(place.Id);

    public bool HasSelectedRecommendation => SelectedRecommendation is not null;
    public bool ShowRecommendationBrowser => !HasSelectedRecommendation;
    public bool IsSelectedRecommendationLoading
    {
        get => _isSelectedRecommendationLoading;
        private set => SetProperty(ref _isSelectedRecommendationLoading, value);
    }

    public string SelectedRecommendationDescription => MapPlaceText.Description(SelectedRecommendation, SelectedRecommendationType);
    public bool ShowSelectedRecommendationDescription => SelectedRecommendationDescription.Length > 0;
    public bool CanBrowseSelectedRecommendations => HasSelectedRecommendation && MapRecommendations.Count > 1;
    public string SelectedRecommendationType =>
        SelectedRecommendation is { } place
            ? MapPlaceText.CategoryKey(place.RefinedType) is { } key ? Text(key)
                : place.RefinedType ?? CategoryLabel(place.Category)
            : string.Empty;
    public string SelectedRecommendationMeta
    {
        get
        {
            if (SelectedRecommendation is null)
            {
                return string.Empty;
            }

            var values = new List<string> { SelectedRecommendationType };
            if (SelectedRecommendation.SuggestedDurationMinutes > 0)
                values.Add(string.Format(Text("AssistantFreeTimeMinutes"), SelectedRecommendation.SuggestedDurationMinutes));
            var neighborhood = SelectedRecommendation.Neighborhood;
            if (CatalogCity(SelectedRecommendation) is { } city)
            {
                var parts = neighborhood.Split(',', StringSplitOptions.TrimEntries);
                neighborhood = parts.Length == 3 ? parts[1] : CityLabel(city);
            }
            if (!string.IsNullOrWhiteSpace(neighborhood)) values.Add(neighborhood);

            return string.Join(" · ", values);
        }
    }

    public string SelectedRecommendationPosition
    {
        get
        {
            if (SelectedRecommendation is null)
            {
                return string.Empty;
            }

            var index = FindSelectedRecommendationIndex();
            return index < 0 ? string.Empty : $"{index + 1} / {MapRecommendations.Count}";
        }
    }

    public int CurrentPage
    {
        get => _currentPage;
        private set
        {
            if (SetProperty(ref _currentPage, value))
            {
                OnPaginationChanged();
            }
        }
    }

    public int TotalPages
    {
        get => _totalPages;
        private set
        {
            if (SetProperty(ref _totalPages, value))
            {
                OnPaginationChanged();
            }
        }
    }

    public int TotalItems
    {
        get => _totalItems;
        private set
        {
            if (SetProperty(ref _totalItems, value))
            {
                OnPropertyChanged(nameof(PageSummary));
                OnPropertyChanged(nameof(HasNearbyRecommendations));
                OnPropertyChanged(nameof(ShowInitialLoading));
                OnPropertyChanged(nameof(ShowEmptyState));
            }
        }
    }

    public bool CanGoPrevious => CurrentPage > 1;
    public bool CanGoNext => CurrentPage < TotalPages;
    public bool HasNearbyRecommendations => TotalItems > 0;
    public bool ShowInitialLoading => IsBusy && !HasNearbyRecommendations;
    private bool _canRetrySearch;
    public bool CanRetrySearch
    {
        get => _canRetrySearch;
        private set
        {
            if (!SetProperty(ref _canRetrySearch, value)) return;
            OnPropertyChanged(nameof(ShowEmptyState));
            OnPropertyChanged(nameof(ShowOfflineSearch));
        }
    }
    public bool ShowOfflineSearch => CanRetrySearch && Connectivity.Current.NetworkAccess != NetworkAccess.Internet;
    public bool ShowEmptyState => HasLoaded && !IsBusy && !HasError && !HasNearbyRecommendations
        && !CanRetrySearch && _searchCancellation is null;
    public bool CanAddToItinerary => sessionService.CanEditItinerary;
    public string PageSummary => TotalItems == 0
        ? Text("MapNoPlaces")
        : string.Format(Text(TotalItems == 1 ? "MapPageSinglePlace" : "MapPageSummary"), CurrentPage, TotalPages, TotalItems);

    // DestinationId scopes the entire Japan catalog. The current mobile DTO has
    // no CitySlug. Only YukuPlaceMapping's structured location starts with a city.
    private static string? CatalogCity(RecommendationDto place)
    {
        if (place.Id == Guid.Empty || !string.Equals(place.Provider, "YUKU", StringComparison.OrdinalIgnoreCase))
            return null;
        var parts = place.Neighborhood.Split(',', StringSplitOptions.TrimEntries);
        return parts.Length is 2 or 3 && parts[0].Length > 0 && parts[^1].Equals("Japan", StringComparison.OrdinalIgnoreCase)
            ? parts[0] : null;
    }

    private static string CityLabel(string city) => city switch
    {
        "Kyoto" => Text("KyotoMapCityKyoto"),
        "Tokyo" => Text("KyotoMapCityTokyo"),
        _ => city
    };

    private static string CategoryLabel(string category) =>
        category.Equals("Hotel", StringComparison.OrdinalIgnoreCase)
            ? Text("KyotoMapHotels")
            : MapPlaceText.CategoryKey(category) is { } key ? Text(key) : category;

    private void UpdateFilters()
    {
        var cities = _catalogSearchIndex.Select(entry => entry.City).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(CityLabel).ToArray();
        var categories = _catalogSearchIndex.Select(entry => entry.Item.Category)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(CategoryLabel).ToArray();
        if (!cities.Contains(_city)) _city = string.Empty;
        if (_category != FavoritesKey && !categories.Contains(_category)) _category = string.Empty;

        MapFilterOption[] cityFilters =
        [
            new("", Text("KyotoMapAllCities"), _city.Length == 0),
            .. cities.Select(city => new MapFilterOption(city, CityLabel(city), _city == city))
        ];
        if (!CityFilters.SequenceEqual(cityFilters))
        {
            CityFilters = cityFilters;
            OnPropertyChanged(nameof(CityFilters));
        }
        MapFilterOption[] categoryFilters =
        [
            new("", Text("KyotoMapAll"), _category.Length == 0),
            .. categories.Select(category => new MapFilterOption(category, CategoryLabel(category), _category == category)),
            new(FavoritesKey, Text("KyotoMapFavorites"), ShowFavoriteHint)
        ];
        if (!CategoryFilters.SequenceEqual(categoryFilters))
        {
            CategoryFilters = categoryFilters;
            OnPropertyChanged(nameof(CategoryFilters));
            OnPropertyChanged(nameof(FavoriteHint));
            OnPropertyChanged(nameof(ShowFavoriteHint));
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task SelectCityAsync(MapFilterOption? option) => SelectFilterAsync(option, city: true);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task SelectCategoryAsync(MapFilterOption? option) => SelectFilterAsync(option, city: false);

    private Task SelectFilterAsync(MapFilterOption? option, bool city)
    {
        CheckAccess(DateTimeOffset.UtcNow);
        var options = city ? CityFilters : CategoryFilters;
        if (option is null || !options.Any(item => item.Key == option.Key)) return Task.CompletedTask;
        var current = city ? _city : _category;
        var next = current == option.Key ? "" : option.Key;
        if (current == next) return Task.CompletedTask;
        ResetSelection();
        if (city) _city = next; else _category = next;
        _favoriteIds = favorites.KnownIds();
        UpdateFilters();
        return SearchAsync();
    }

    // A detail page can toggle a favorite while the same bootstrap is retained.
    private void RefreshFavorites()
    {
        var known = favorites.KnownIds();
        if (_favoriteIds.SetEquals(known)) return;
        _favoriteIds = known;
        if (ShowFavoriteHint) ApplyLocalResults(CurrentPage, preserveSelection: true);
        if (SelectedRecommendation is { } selected)
            SelectedRecommendation = WithKnownFavorite(selected);
        OnPropertyChanged(nameof(IsSelectedFavorite));
    }

    private RecommendationDto WithKnownFavorite(RecommendationDto place)
    {
        var saved = _favoriteIds.Contains(place.Id);
        return saved || place.IsFavorite.HasValue ? place with { IsFavorite = saved } : place;
    }

    public void ResetForNewSession()
    {
        _appliedBootstrap = null;
        _lastAutomaticRefresh = default;
        ResetLoadState();
        _allNearbyRecommendations.Clear();
        _catalogSearchIndex.Clear();
        MapRecommendations = [];
        _category = _city = string.Empty;
        _favoriteIds = new HashSet<Guid>();
        CityFilters = [];
        CategoryFilters = [];
        OnPropertyChanged(nameof(CityFilters));
        OnPropertyChanged(nameof(CategoryFilters));
        OnPropertyChanged(nameof(ShowFavoriteHint));
        OnPropertyChanged(nameof(FavoriteHint));
        VisibleNearbyRecommendations = [];
        _entitlements = null;
        _sourceEntitlements = null;
        SelectedRecommendation = null;
        IsSelectedRecommendationLoading = false;
        CurrentPage = 1;
        TotalPages = 1;
        TotalItems = 0;
        SearchText = string.Empty;
        CanRetrySearch = false;
        _activeSearchQuery = null;
        CancelSearch();
        _externalSearchCache.Clear();
        CancelDetails(); _detailCache.Clear();
        _unavailableIds.Clear();
        OnPropertyChanged(nameof(MapRecommendations));
        OnPropertyChanged(nameof(CanAddToItinerary));
    }

    [RelayCommand]
    private Task LoadNearbyRecommendationsAsync()
    {
        bootstrapStore.Invalidate();
        return LoadAsync(ct => LoadNearbyRecommendationsLocalFirstAsync(ct));
    }

    private string MapScope => $"{sessionService.ContextVersion}-{sessionService.CurrentUserId}-{sessionService.CurrentTripId}-{sessionService.AccessMode}-{sessionService.ExperienceMode}-{System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName}";

    public Task EnsureLoadedAsync()
    {
        var scope = MapScope;
        if (_loadedMapScope != scope)
        {
            ResetForNewSession();
            _loadedMapScope = scope;
        }
        if (!sessionService.HasSession || !sessionService.HasKnownValidAccess)
        {
            ResetForNewSession();
            sessionService.Clear();
            return LoadAsync(ct => LoadNearbyRecommendationsLocalFirstAsync(ct));
        }
        CheckAccess(DateTimeOffset.UtcNow);
        RefreshFavorites();
        if (HasLoaded && sessionService.HasSession && sessionService.HasKnownValidAccess
            && bootstrapStore.HasFreshSnapshot()) return ApplyCachedSnapshotAsync();
        if (HasLoaded && DateTimeOffset.UtcNow - _lastAutomaticRefresh < TimeSpan.FromMinutes(5))
            return ApplyCachedSnapshotAsync();
        _lastAutomaticRefresh = DateTimeOffset.UtcNow;
        if (HasLoaded) return LoadNearbyRecommendationsLocalFirstAsync(CancellationToken.None);
        return LoadAsync(async ct =>
        {
            await LoadNearbyRecommendationsLocalFirstAsync(ct);
        });
    }

    [RelayCommand]
    private Task SelectRecommendationAsync(RecommendationDto? recommendation)
    {
        if (recommendation is null || !IsUnlocked(recommendation))
        {
            return Task.CompletedTask;
        }

        var mapIndex = FindIndex(recommendation.SelectionKey);
        if (mapIndex < 0) return Task.CompletedTask;
        recommendation = MapRecommendations[mapIndex];
        var targetPage = mapIndex / PageSize + 1;
        if (targetPage != CurrentPage) ApplyPage(targetPage);
        SelectedRecommendation = WithKnownFavorite(_detailCache.GetValueOrDefault(recommendation.SelectionKey)
            ?? recommendation);
        return Task.CompletedTask;
    }

    public void CancelDetails()
    {
        _detailCancellation?.Cancel(); _detailCancellation?.Dispose(); _detailCancellation = null;
        IsSelectedRecommendationLoading = false;
    }

    [RelayCommand]
    private void ClearRecommendationSelection()
    {
        ResetSelection();
    }

    public void ResetSelection()
    {
        SelectedRecommendation = null;
        IsSelectedRecommendationLoading = false;
    }

    [RelayCommand]
    private Task SelectPreviousRecommendationAsync() => SelectAdjacentRecommendationAsync(-1);

    [RelayCommand]
    private Task SelectNextRecommendationAsync() => SelectAdjacentRecommendationAsync(1);

    [RelayCommand]
    private async Task OpenDetailAsync()
    {
        CheckAccess(DateTimeOffset.UtcNow);
        if (SelectedRecommendation is not { } place || !ShowOpenDetail || !IsUnlocked(place)) return;
        await Shell.Current.GoToAsync(nameof(RecommendationDetailPage),
            new ShellNavigationQueryParameters { ["Recommendation"] = place });
    }

    [RelayCommand]
    private async Task AddToItineraryAsync(RecommendationDto? recommendation)
    {
        if (recommendation is null || !IsCurrentMapPlace(recommendation)) return;
        await RouteToItineraryAsync(recommendation);
    }

    // A queued command can still carry the previous profile's DTO, even in the same city.
    private bool IsCurrentMapPlace(RecommendationDto place) =>
        IsUnlocked(place) && FindIndex(place.SelectionKey) >= 0
        && (ReferenceEquals(place, SelectedRecommendation)
            || MapRecommendations.Any(current => ReferenceEquals(current, place))
            || _appliedBootstrap?.Recommendations.Any(current => ReferenceEquals(current, place)) == true);

    // The Free map never loads this ViewModel's paid catalog or its grants.
    // Its preview authorizes only a recommendation that is free without grants.
    internal Task AddFreePlaceAsync(RecommendationDto recommendation) =>
        sessionService.IsFreeMapPreview && sessionService.HasSession && sessionService.HasKnownValidAccess
        && CatalogAccess.Allows(null, recommendation)
            ? RouteToItineraryAsync(recommendation) : Task.CompletedTask;

    private async Task RouteToItineraryAsync(RecommendationDto recommendation)
    {
        var requiresPass = !sessionService.CanEditItinerary;
        if (requiresPass || sessionService.RequiresTripSetup)
        {
            pendingStore.Set(recommendation);
            var requested = pendingStore.Action;
            try
            {
                if (requiresPass) await PaywallNavigation.OpenAsync(PaywallEntryPoint.Map, limitReached: true);
                else await BuilderSetupNavigation.OpenAsync();
            }
            catch
            {
                // A failed or cancelled navigation must not seed a later trip.
                if (ReferenceEquals(pendingStore.Action, requested)) pendingStore.TakeAction();
                throw;
            }
            return;
        }

        await Shell.Current.GoToAsync(
            nameof(ItineraryItemEditorPage),
            new Dictionary<string, object> { ["Recommendation"] = recommendation });
    }

    [RelayCommand]
    private async Task OpenInGoogleMapsAsync(RecommendationDto? recommendation)
    {
        if (recommendation is null || !IsCurrentMapPlace(recommendation))
        {
            return;
        }

        var version = sessionService.ContextVersion;
        var opened = await GoogleMapsLauncher.OpenAsync(recommendation);
        if (!opened && version == sessionService.ContextVersion && IsCurrentMapPlace(recommendation))
        {
            StatusMessage = Text("MapOpenFailed");
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SearchAsync()
    {
        CheckAccess(DateTimeOffset.UtcNow);
        CancelSearch();
        CanRetrySearch = false;
        var searchQuery = SearchText?.Trim() ?? string.Empty;
        if (_appliedBootstrap is null)
        {
            StatusMessage = searchQuery.Length == 0 ? null : Text("MapSearchFailed");
            return;
        }
        _activeSearchQuery = searchQuery.Length == 0 ? null : searchQuery;
        StatusMessage = null;
        ApplyLocalResults(1, preserveSelection: false);
        if (_activeSearchQuery is null || MapRecommendations.Count > 0) return;
        if (_appliedBootstrap?.CatalogAvailable != true)
        {
            StatusMessage = Text("MapSearchFailed");
            return;
        }
        if (ShowFavoriteHint || !CanSearchGoogle || searchQuery.Length is < 3 or > 200)
        {
            StatusMessage = Text("MapSearchEmpty");
            return;
        }

        var searchKey = $"google:{MapScope}:{_city}:{_category}:{searchQuery}";
        if (_externalSearchCache.TryGetValue(searchKey, out var cachedResults))
        {
            ApplyResults(cachedResults.Where(IsUnlocked).ToArray(), 1, preserveSelection: false);
            return;
        }

        if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
        {
            CanRetrySearch = true;
            StatusMessage = Text("KyotoMapOfflineHelp");
            return;
        }
        var operation = new CancellationTokenSource();
        _searchCancellation = operation;
        OnPropertyChanged(nameof(ShowEmptyState));
        var contextVersion = sessionService.ContextVersion;
        bool Current() => !operation.IsCancellationRequested && ReferenceEquals(_searchCancellation, operation)
            && sessionService.ContextVersion == contextVersion && CanSearchGoogle
            && string.Equals(SearchText?.Trim(), searchQuery, StringComparison.Ordinal);
        try
        {
            var token = await sessionService.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token) || !Current()) return;
            var result = await apiClient.SearchPlacesResultAsync(
                token,
                new PlaceSearchRequest(searchQuery, City: _city.Length == 0 ? null : _city, IncludeGoogle: true),
                operation.Token);
            if (!Current()) return;
            if (result.IsUnauthorized)
            {
                sessionService.Clear();
                await Shell.Current.GoToAsync("//login");
                return;
            }
            if (result.Value is not { } results)
            {
                CanRetrySearch = true;
                StatusMessage = Text("MapGoogleUnavailable");
                return;
            }
            var matches = results.Where(place => IsUnlocked(place) && MatchesFilters(place, CatalogCity(place)))
                .DistinctBy(place => place.SelectionKey).ToArray();
            if (matches.Length > 0 && matches.All(place => place.Id == Guid.Empty))
            {
                if (_externalSearchCache.Count >= 20) _externalSearchCache.Remove(_externalSearchCache.Keys.First());
                _externalSearchCache[searchKey] = matches;
            }
            StatusMessage = matches.Length == 0 ? Text("MapSearchEmpty") : null;
            ApplyResults(matches, 1, preserveSelection: false);
        }
        catch (OperationCanceledException)
        {
            // Expected while the user keeps typing or leaves the page.
        }
        catch (Exception exception)
        {
            logger.LogWarning("Map place search failed ({Reason}).", exception.GetType().Name);
            if (Current())
            {
                CanRetrySearch = true;
                StatusMessage = Text("MapSearchFailed");
            }
        }
        finally
        {
            if (ReferenceEquals(_searchCancellation, operation))
            {
                _searchCancellation = null;
                OnPropertyChanged(nameof(ShowEmptyState));
            }
            operation.Dispose();
        }
    }

    public void CancelSearch()
    {
        var operation = Interlocked.Exchange(ref _searchCancellation, null);
        operation?.Cancel();
        if (operation is not null) OnPropertyChanged(nameof(ShowEmptyState));
    }

    private bool MatchesFilters(RecommendationDto place, string? city)
    {
        if (_city.Length != 0 && !string.Equals(_city, city, StringComparison.OrdinalIgnoreCase))
        {
            // Search results from Google expose a formatted address rather than
            // the YUKU location format. Don't label an unknown city as a match.
            if (place.Id != Guid.Empty || !place.Neighborhood.Split(',', StringSplitOptions.TrimEntries)
                    .Contains(_city, StringComparer.OrdinalIgnoreCase)) return false;
        }
        return ShowFavoriteHint ? _favoriteIds.Contains(place.Id)
            : _category.Length == 0 || _category.Equals(place.Category, StringComparison.OrdinalIgnoreCase);
    }

    private void ApplyLocalResults(int page, bool preserveSelection)
    {
        var filtered = _catalogSearchIndex.Where(entry => MatchesFilters(entry.Item, entry.City));
        if (_activeSearchQuery is null)
        {
            ApplyResults(filtered.Select(entry => entry.Item).ToArray(), page, preserveSelection);
            return;
        }

        var score = CatalogSearch.CreateNormalizedFieldScorer(_activeSearchQuery);
        var results = filtered.Select(entry => new
            {
                entry.Item,
                Score = score(entry.NormalizedTitle, entry.NormalizedMetadata, entry.NormalizedDescription)
            })
            .Where(candidate => candidate.Score > 0)
            .OrderByDescending(candidate => candidate.Score)
            .ThenBy(candidate => candidate.Item.Title)
            .Select(candidate => candidate.Item)
            .ToArray();
        ApplyResults(results, page, preserveSelection);
    }

    // Pins, the paginated list and both preview arrows share this exact set.
    private void ApplyResults(IReadOnlyList<RecommendationDto> results, int page, bool preserveSelection)
    {
        var previous = preserveSelection ? SelectedRecommendation?.SelectionKey : null;
        MapRecommendations = results;
        var index = FindIndex(previous);
        if (index < 0) ResetSelection();
        ApplyPage(index < 0 ? page : index / PageSize + 1);
        if (index >= 0)
            SelectedRecommendation = WithKnownFavorite(_detailCache.GetValueOrDefault(previous!) ?? results[index]);
        OnPropertyChanged(nameof(MapRecommendations));
    }

    private void ApplyPage(int page)
    {
        TotalItems = MapRecommendations.Count;
        TotalPages = Math.Max(1, (int)Math.Ceiling(TotalItems / (double)PageSize));
        CurrentPage = Math.Clamp(page, 1, TotalPages);
        VisibleNearbyRecommendations = MapRecommendations.Skip((CurrentPage - 1) * PageSize).Take(PageSize).ToArray();
        OnPropertyChanged(nameof(CanBrowseSelectedRecommendations));
        OnPropertyChanged(nameof(SelectedRecommendationPosition));
    }

    [RelayCommand]
    private void PreviousPage()
    {
        if (!CanGoPrevious) return;
        ResetSelection();
        ApplyPage(CurrentPage - 1);
    }

    [RelayCommand]
    private void NextPage()
    {
        if (!CanGoNext) return;
        ResetSelection();
        ApplyPage(CurrentPage + 1);
    }

    private async Task LoadNearbyRecommendationsLocalFirstAsync(CancellationToken cancellationToken = default)
    {
        var contextVersion = sessionService.ContextVersion;
        var usableContentStopwatch = Stopwatch.StartNew();
        var usableContentLogged = false;
        var token = await sessionService.GetTokenAsync();
        if (contextVersion != sessionService.ContextVersion || cancellationToken.IsCancellationRequested) return;
        if (string.IsNullOrWhiteSpace(token))
        {
            sessionService.Clear();
            await Shell.Current.GoToAsync("//login");
            return;
        }

        var resetPage = _allNearbyRecommendations.Count == 0;
        var cached = await bootstrapStore.GetCachedAsync(cancellationToken: cancellationToken);
        if (contextVersion != sessionService.ContextVersion || cancellationToken.IsCancellationRequested) return;
        if (cached is not null)
        {
            ApplyBootstrap(cached.Value, resetPage);
            logger.LogInformation(
                "Map usable content available in {ElapsedMs}ms. Source=cache; Items={ItemCount}.",
                usableContentStopwatch.Elapsed.TotalMilliseconds,
                VisibleNearbyRecommendations.Count);
            usableContentLogged = true;
            MarkLastUpdated(cached.SavedAt);
            resetPage = false;

            if (bootstrapStore.HasFreshSnapshot())
            {
                StatusMessage = null;
                return;
            }

            StatusMessage = OfflineCacheService.FormatSavedAt(cached.SavedAt);
        }

        try
        {
            var result = await bootstrapStore.RefreshResultAsync(token, cancellationToken: cancellationToken);
            if (contextVersion != sessionService.ContextVersion || cancellationToken.IsCancellationRequested) return;
            if (result.IsUnauthorized)
            {
                sessionService.Clear();
                await Shell.Current.GoToAsync("//login");
                return;
            }

            if (result.Status == ApiCallStatus.Forbidden) CheckAccess(DateTimeOffset.UtcNow);
            if (result.Value is { } bootstrap)
            {
                if (bootstrap.CatalogAvailable) _unavailableIds.Clear();
                ApplyBootstrap(bootstrap, resetPage);
                if (!usableContentLogged)
                {
                    logger.LogInformation(
                        "Map usable content available in {ElapsedMs}ms. Source=network; Items={ItemCount}.",
                        usableContentStopwatch.Elapsed.TotalMilliseconds,
                        VisibleNearbyRecommendations.Count);
                }
                MarkLastUpdated(DateTimeOffset.UtcNow);
                StatusMessage = null;
            }
            else if (cached is null)
            {
                throw new HttpRequestException(Text("MapLoadError"));
            }
        }
        catch
        {
            if (cached is null)
            {
                throw;
            }

            StatusMessage = string.Format(Text("MapOfflineSaved"), cached.SavedAt.ToLocalTime());
        }
    }

    private void ApplyBootstrap(MobileBootstrapDto bootstrap, bool resetPage)
    {
        if (!sessionService.HasSession || !sessionService.HasKnownValidAccess || _loadedMapScope != MapScope
            || bootstrap.Entitlements.UserId != sessionService.CurrentUserId
            || bootstrap.Schedule is { } trip && trip.TripId != sessionService.CurrentTripId)
        {
            ResetForNewSession();
            return;
        }
        bootstrap = CatalogAccess.Project(sessionService, bootstrap, DateTimeOffset.UtcNow);
        RefreshCapabilities();
        if (ReferenceEquals(_appliedBootstrap, bootstrap)) return;
        _appliedBootstrap = bootstrap;
        _entitlements = bootstrap.Entitlements;
        _sourceEntitlements = bootstrapStore.CurrentEntitlements;
        var recommendations = (bootstrap.Recommendations ?? [])
            .Where(place => place.DestinationId == bootstrap.Destination.Id && !_unavailableIds.Contains(place.Id)
                && CatalogAccess.Allows(_entitlements, place))
            .Select(recommendation => recommendation with
            {
                DistanceKm = CalculateDistanceKm(
                    TokyoStationLatitude,
                    TokyoStationLongitude,
                    recommendation.Latitude,
                    recommendation.Longitude)
            })
            .OrderBy(recommendation => recommendation.DistanceKm ?? decimal.MaxValue)
            .ThenBy(recommendation => recommendation.Title)
            .ToList();

        ApplyRecommendations(recommendations, resetPage);
    }

    internal void CheckAccess(DateTimeOffset now)
    {
        if (_appliedBootstrap is not { } loaded) return;
        if (!sessionService.HasSession || !sessionService.HasKnownValidAccess || _loadedMapScope != MapScope
            || sessionService.CurrentUserId != loaded.Entitlements.UserId
            || loaded.Schedule is { } trip && trip.TripId != sessionService.CurrentTripId)
        {
            ResetForNewSession();
            return;
        }
        RefreshCapabilities();
        var latest = bootstrapStore.CurrentEntitlements;
        if (latest is not null && !ReferenceEquals(_sourceEntitlements, latest))
            loaded = loaded with { Entitlements = latest };
        else
        {
            var active = CatalogAccess.Active(sessionService, _entitlements, now);
            if (ReferenceEquals(active, _entitlements) || active is null && _entitlements?.Entitlements.Count == 0) return;
        }
        CancelSearch();
        _externalSearchCache.Clear();
        ApplyBootstrap(CatalogAccess.Project(sessionService, loaded, now), resetPage: true);
    }

    private void RefreshCapabilities()
    {
        var edit = CanAddToItinerary;
        if (_couldEdit != edit)
        {
            _couldEdit = edit;
            OnPropertyChanged(nameof(CanAddToItinerary));
        }
        var search = CanSearchGoogle;
        if (_couldSearchGoogle == search) return;
        _couldSearchGoogle = search;
        OnPropertyChanged(nameof(CanSearchGoogle));
        if (search) return;
        CancelSearch();
        _externalSearchCache.Clear();
        if (MapRecommendations.Any(place => place.Id == Guid.Empty))
            ApplyLocalResults(1, preserveSelection: false);
    }

    private async Task ApplyCachedSnapshotAsync()
    {
        var version = sessionService.ContextVersion;
        var cached = await bootstrapStore.GetCachedAsync();
        if (version == sessionService.ContextVersion && cached is not null) ApplyBootstrap(cached.Value, resetPage: false);
    }

    private void ApplyRecommendations(IReadOnlyList<RecommendationDto> recommendations, bool resetPage)
    {
        if (!resetPage && MapContentComparison.SameCatalog(_allNearbyRecommendations, recommendations)) return;
        CancelSearch();
        CancelDetails();
        _detailCache.Clear();
        _externalSearchCache.Clear();
        _allNearbyRecommendations.Clear();
        _allNearbyRecommendations.AddRange(recommendations);
        var oldSearch = new Dictionary<string, CatalogSearchEntry>(StringComparer.Ordinal);
        foreach (var entry in _catalogSearchIndex) oldSearch.TryAdd(entry.Item.SelectionKey, entry);
        _catalogSearchIndex.Clear();
        foreach (var recommendation in recommendations)
        {
            if (oldSearch.TryGetValue(recommendation.SelectionKey, out var existing)
                && MapContentComparison.SameSearchInputs(existing.Item, recommendation))
                _catalogSearchIndex.Add(existing with { Item = recommendation });
            else _catalogSearchIndex.Add(new(recommendation, CatalogCity(recommendation),
                CatalogSearch.Normalize(recommendation.Title),
                CatalogSearch.Normalize($"{recommendation.Neighborhood} {recommendation.Category} {recommendation.RefinedType} {string.Join(' ', recommendation.Tags)}"),
                CatalogSearch.Normalize(recommendation.Description)));
        }
        UpdateFilters();
        ApplyLocalResults(resetPage ? 1 : CurrentPage, preserveSelection: true);
    }

    private Task SelectAdjacentRecommendationAsync(int offset)
    {
        if (!CanBrowseSelectedRecommendations) return Task.CompletedTask;
        var index = FindSelectedRecommendationIndex();
        if (index < 0) return Task.CompletedTask;
        var next = (index + offset + MapRecommendations.Count) % MapRecommendations.Count;
        return SelectRecommendationAsync(MapRecommendations[next]);
    }

    private async Task LoadSelectedRecommendationDetailAsync(RecommendationDto recommendation)
    {
        if (recommendation.Id == Guid.Empty)
        {
            IsSelectedRecommendationLoading = false;
            return;
        }
        CancelDetails(); var context = sessionService.ContextVersion;
        var operation = _detailCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        IsSelectedRecommendationLoading = true;
        try
        {
            var token = await sessionService.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token))
            {
                return;
            }

            bool Current() => context == sessionService.ContextVersion && !operation.IsCancellationRequested
                && SelectedRecommendation?.SelectionKey == recommendation.SelectionKey
                && ReferenceEquals(_detailCancellation, operation) && IsUnlocked(recommendation);
            if (!Current() || sessionService.CurrentUserId is not Guid userId) return;
            var result = await apiClient.GetPlaceDetailResultAsync(token, recommendation.Id, operation.Token);
            if (!Current()) return;
            if (result.Status is ApiCallStatus.Unauthorized or ApiCallStatus.Forbidden)
            {
                await CatalogAccess.RecordFailureAsync(sessionService, userId, sessionService.CurrentTripId,
                    context, token, result.Status);
                CheckAccess(DateTimeOffset.UtcNow);
                if (!Current()) return;
            }
            if (result.Status is ApiCallStatus.NotFound or ApiCallStatus.Forbidden
                || result.Value is { } denied && !IsUnlocked(denied))
            {
                _unavailableIds.Add(recommendation.Id);
                ApplyRecommendations(_allNearbyRecommendations.Where(p => p.Id != recommendation.Id).ToArray(), false);
                return;
            }
            if (result.Value is not { } detail || detail.Id != recommendation.Id) return;
            if (detail.IsFavorite is bool saved)
            {
                await favorites.ObserveAsync(userId, detail.Id, saved, context, operation.Token);
                if (!Current()) return;
                RefreshFavorites();
                if (!Current()) return;
            }
            detail = detail with { DistanceKm = recommendation.DistanceKm };
            _detailCache[recommendation.SelectionKey] = detail;
            SelectedRecommendation = WithKnownFavorite(detail);
        }
        catch
        {
            // Keep the cached summary available when the detail endpoint is offline.
        }
        finally
        {
            if (ReferenceEquals(_detailCancellation, operation))
            {
                IsSelectedRecommendationLoading = false;
                _detailCancellation = null; operation.Dispose();
            }
        }
    }

    private int FindSelectedRecommendationIndex() => FindIndex(SelectedRecommendation?.SelectionKey);

    private int FindIndex(string? key)
    {
        if (key is null) return -1;
        for (var index = 0; index < MapRecommendations.Count; index++)
            if (MapRecommendations[index].SelectionKey == key) return index;
        return -1;
    }

    private bool IsUnlocked(RecommendationDto recommendation)
    {
        var current = bootstrapStore.CurrentEntitlements;
        var grants = ReferenceEquals(current, _sourceEntitlements) ? _entitlements : current;
        return sessionService.HasSession && sessionService.HasKnownValidAccess && _loadedMapScope == MapScope
            && (recommendation.Id != Guid.Empty || CanSearchGoogle)
            && _appliedBootstrap?.Destination.Id == recommendation.DestinationId && !_unavailableIds.Contains(recommendation.Id)
            && CatalogAccess.Allows(CatalogAccess.Active(sessionService, grants, DateTimeOffset.UtcNow), recommendation);
    }

    private static decimal CalculateDistanceKm(
        decimal originLatitude,
        decimal originLongitude,
        decimal targetLatitude,
        decimal targetLongitude)
    {
        const double earthRadiusKm = 6371;

        static double ToRadians(decimal degrees) => (double)degrees * Math.PI / 180;

        var latitudeDelta = ToRadians(targetLatitude - originLatitude);
        var longitudeDelta = ToRadians(targetLongitude - originLongitude);
        var originLatitudeRadians = ToRadians(originLatitude);
        var targetLatitudeRadians = ToRadians(targetLatitude);

        var a = Math.Sin(latitudeDelta / 2) * Math.Sin(latitudeDelta / 2)
            + Math.Cos(originLatitudeRadians) * Math.Cos(targetLatitudeRadians)
            * Math.Sin(longitudeDelta / 2) * Math.Sin(longitudeDelta / 2);

        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));

        return Math.Round((decimal)(earthRadiusKm * c), 2);
    }

    private void OnPaginationChanged()
    {
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(PageSummary));
    }

    protected override void OnLoadStateChanged()
    {
        OnPropertyChanged(nameof(ShowInitialLoading));
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    private sealed record CatalogSearchEntry(
        RecommendationDto Item,
        string? City,
        string NormalizedTitle,
        string NormalizedMetadata,
        string NormalizedDescription);
}
