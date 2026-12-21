using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class ItineraryItemEditorViewModel(
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    MobileBootstrapStore bootstrapStore,
    MobileTodayStore todayStore,
    MapViewModel mapViewModel,
    BuilderTripStore builderTripStore,
    DayPlannerStore drafts,
    ILocalReservationNotifications notifications) : ViewModelBase
{
    private RecommendationDto? _recommendation;
    private DateTime _date = DateTime.Today;
    private DateTime _minimumDate = DateTime.Today;
    private DateTime _maximumDate = DateTime.Today.AddYears(2);
    private static readonly string[] PeriodKeys = ["morning", "midday", "afternoon", "night"];
    private readonly string[] _periods = Array.ConvertAll(PeriodKeys, TripDayOverview.PeriodLabel);
    private int _selectedPeriodIndex = Array.IndexOf(PeriodKeys, "afternoon");
    private bool _useExactTime;
    private bool _reminderEnabled;
    public bool ReminderEnabled { get => _reminderEnabled; set { if (SetProperty(ref _reminderEnabled, value)) RefreshReminderPreview(); } }
    private string? _tripTimeZone;
    private string _reminderPreview = string.Empty;
    public string ReminderPreview { get => _reminderPreview; private set => SetProperty(ref _reminderPreview, value); }
    // Keep the wall clock in the plan's zone, even when the editor opens abroad.
    private string? ReservationTimeZone => IsTransfer ? _tripTimeZone : _existingItem?.TimeZoneId ?? _tripTimeZone;
    public string ReservationTimeZoneLabel => string.IsNullOrWhiteSpace(ReservationTimeZone) ? string.Empty
        : string.Format(CultureInfo.CurrentUICulture,
            LocalizationResourceManager.Instance[IsTransfer ? "KyotoVisitLocalTime" : "ItemTimeZone"], ReservationTimeZone);

    private void SetTripTimeZone(string? zone)
    {
        _tripTimeZone = zone;
        if (zone is null)
        {
            TripDestination = string.Empty;
            _transferPlaceOpen = false;
            _segments = [];
            _transferRoute = [];
            NotifyTransferDay();
        }
        RefreshReminderPreview();
    }

    private bool IsValidStart() => Time >= TimeSpan.Zero && Time < TimeSpan.FromDays(1)
        && ReservationLocalTime.ConvertStart(DateOnly.FromDateTime(Date), TimeOnly.FromTimeSpan(Time),
            ReservationTimeZone, TimeZoneInfo.Utc).HasValue;

    public void RefreshReminderPreview() => RefreshReminderPreview(DateTimeOffset.UtcNow, TimeZoneInfo.Local);

    internal void RefreshReminderPreview(DateTimeOffset now, TimeZoneInfo phoneZone)
    {
        OnPropertyChanged(nameof(ReservationTimeZoneLabel));
        OnPropertyChanged(nameof(CanChooseReminder));
        if (!ShowStartTime || !ReminderEnabled) { ReminderPreview = string.Empty; return; }
        if (!IsValidStart()) { ReminderPreview = LocalizationResourceManager.Instance["ItemUnknownTimeZone"]; return; }
        if (IsTransfer && !IsValidArrival()) { ReminderPreview = string.Empty; return; }
        var upcoming = ReservationReminderPolicy.Create(Guid.Empty, _existingItem?.Type ?? ReservationType.Event,
            DateOnly.FromDateTime(Date), TimeOnly.FromTimeSpan(Time), ReservationTimeZone!, TitleText, now, false);
        ReminderPreview = upcoming.Count == 0 ? LocalizationResourceManager.Instance["ItemNoUpcomingReminder"]
            : string.Format(CultureInfo.CurrentUICulture, LocalizationResourceManager.Instance["ItemNextReminder"],
                phoneZone.Id, string.Join(Environment.NewLine, upcoming.Select(item =>
                    TimeZoneInfo.ConvertTime(item.NotifyAtUtc, phoneZone).ToString("f", CultureInfo.CurrentUICulture))));
    }

    public string ReminderHint => LocalizationResourceManager.Instance[
        notifications.PreviewOnly ? "ItemReminderPreviewOnly" : "ItemReminderHint"];

    [RelayCommand]
    private Task TestReminderAsync() => LoadAsync(async () =>
    {
        if (notifications.PreviewOnly)
        {
            StatusMessage = ReminderHint;
            return;
        }
        if (!await notifications.RequestPermissionAsync())
        {
            ErrorMessage = LocalizationResourceManager.Instance["ItemReminderPermission"];
            return;
        }
        await notifications.ShowTestAsync(LocalizationResourceManager.Instance["ItemTestReminder"],
            LocalizationResourceManager.Instance["ItemTestReminderBody"]);
        StatusMessage = LocalizationResourceManager.Instance["ItemTestReminderSent"];
    });
    private TimeSpan _time = new(15, 0, 0);
    private string _durationMinutes = string.Empty;
    private ItineraryFlexibility _flexibility = ItineraryFlexibility.FixedByTraveler;
    private string _notes = string.Empty;
    private string _titleText = string.Empty;
    private string _locationName = string.Empty;
    private string _address = string.Empty;
    private readonly ItineraryEditorContext _editorContext = new();
    private int _revision { get => _editorContext.Revision; set => _editorContext.Revision = value; }
    private ScheduleItemDto? _existingItem;
    public bool IsNewItem => _existingItem is null;
    public bool IsExistingItem => _existingItem is not null;
    [RelayCommand]
    private async Task OpenJournalAsync()
    {
        if (_existingItem is null) return;
        var store = MauiProgram.Services.GetRequiredService<JournalStore>();
        var scope = store.Scope();
        var entries = await store.LoadAsync(scope, [_existingItem], false, default);
        var memory = entries.FirstOrDefault(x => x.Note.ActivityId == _existingItem.Id)
            ?? new JournalMemory(new(_existingItem.Id, scope.TripId, _existingItem.Title, _existingItem.City,
                _existingItem.Date, "", 0, DateTimeOffset.UtcNow));
        await Shell.Current.Navigation.PushModalAsync(new Pages.JournalMemoryPage(scope, memory, _existingItem));
    }
    private IReadOnlyList<BuilderTripSetupSegmentDto> _segments = [];
    private IReadOnlyList<string> _transferRoute = [];
    private bool _isTransfer;
    private bool _transferPlaceOpen;
    private string _tripDestination = string.Empty;
    private TimeSpan _arrivalTime = new(16, 0, 0);
    public string TripDestination { get => _tripDestination; private set => SetProperty(ref _tripDestination, value); }
    public bool CanChooseTransfer => _transferRoute.Count == 2;
    public bool IsOrdinaryPlan => !IsTransfer;
    public bool ShowTransferTimes => IsTransfer && CanChooseTransfer;
    public string TransferOrigin => ShowTransferTimes ? _transferRoute[0] : string.Empty;
    public string TransferDestination => ShowTransferTimes ? _transferRoute[1] : string.Empty;
    public bool ShowPlaceArea => !IsTransfer || ShowTransferTimes && _transferPlaceOpen;
    public bool ShowStartTime => UseExactTime && !TransferDayInvalid;
    public bool TransferDayInvalid => IsTransfer && !CanChooseTransfer;
    public bool CanChooseReminder => ShowStartTime && IsValidStart() && (!IsTransfer || IsValidArrival());
    public string ReminderQuestion => LocalizationResourceManager.Instance[IsTransfer ? "KyotoVisitReminder" : "ItemReminderQuestion"];
    public string TransferChoiceLabel => CanChooseTransfer
        ? string.Format(CultureInfo.CurrentUICulture, LocalizationResourceManager.Instance["ItemTransferChoice"], _transferRoute[0], _transferRoute[1])
        : string.Empty;
    public bool IsTransfer
    {
        get => _isTransfer;
        set
        {
            if (!SetProperty(ref _isTransfer, value)) return;
            CancelPlaceSearch();
            _transferPlaceOpen = false;
            if (value) UseExactTime = true;
            OnPropertyChanged(nameof(IsOrdinaryPlan));
            OnPropertyChanged(nameof(EditorTitle));
            OnPropertyChanged(nameof(SaveButtonText));
            OnPropertyChanged(nameof(ReminderQuestion));
            NotifyTransferDay();
            RefreshReminderPreview();
        }
    }
    public TimeSpan ArrivalTime { get => _arrivalTime; set { if (SetProperty(ref _arrivalTime, value)) RefreshReminderPreview(); } }

    private bool IsValidArrival() => ArrivalTime > Time && ArrivalTime < TimeSpan.FromDays(1)
        && ArrivalTime.Ticks % TimeSpan.TicksPerMinute == 0 && Time.Ticks % TimeSpan.TicksPerMinute == 0
        && ReservationLocalTime.ConvertStart(DateOnly.FromDateTime(Date), TimeOnly.FromTimeSpan(ArrivalTime),
            ReservationTimeZone, TimeZoneInfo.Utc).HasValue;

    [RelayCommand]
    private void ToggleTransferPlace()
    {
        if (!ShowTransferTimes) return;
        _transferPlaceOpen = !_transferPlaceOpen;
        if (!_transferPlaceOpen) CancelPlaceSearch();
        OnPropertyChanged(nameof(ShowPlaceArea));
    }

    private void NotifyTransferDay()
    {
        OnPropertyChanged(nameof(CanChooseTransfer));
        OnPropertyChanged(nameof(TransferChoiceLabel));
        OnPropertyChanged(nameof(ShowTransferTimes));
        OnPropertyChanged(nameof(ShowPlaceArea));
        OnPropertyChanged(nameof(TransferOrigin));
        OnPropertyChanged(nameof(TransferDestination));
        OnPropertyChanged(nameof(ShowStartTime));
        OnPropertyChanged(nameof(TransferDayInvalid));
    }
    private CancellationTokenSource? _placeSearch;
    private string _placeSessionToken = Guid.NewGuid().ToString();
    private string? _selectedGooglePlaceId;
    private Guid? _selectedCatalogId;
    private string? _selectedPlaceCity;
    private bool _placeWasChanged;
    private IReadOnlyList<string> SearchCities
    {
        get
        {
            if (ShowTransferTimes) return [_transferRoute[0]];
            var cities = TripCityScope.ForDate(_segments, DateOnly.FromDateTime(Date));
            return cities.Count > 0 ? cities : [CurrentCity.Trim()];
        }
    }
    private decimal? _selectedLatitude;
    private decimal? _selectedLongitude;
    private string _currentCity = string.Empty;
    private string _fallbackCity = string.Empty;
    private string? _placeSearchMessage;
    private bool _applyingPlaceSelection;
    private bool _changingPlace;
    private readonly Dictionary<string, IReadOnlyList<PlaceSuggestionDto>> _placeSuggestionCache = new(StringComparer.Ordinal);

    public IReadOnlyList<string> Periods => _periods;
    public IReadOnlyList<VisitPeriodOption> PeriodOptions => PeriodKeys.Select((key, index) =>
        new VisitPeriodOption(index, key, _periods[index], index == _selectedPeriodIndex)).ToArray();
    public ObservableCollection<PlaceSuggestionDto> PlaceSuggestions { get; } = [];
    public bool ShowTitleInput => _recommendation is null && !_selectedCatalogId.HasValue && string.IsNullOrWhiteSpace(_selectedGooglePlaceId);
    public bool HasLinkedPlace => !ShowTitleInput;
    public bool ShowPlaceSummary => HasLinkedPlace && !_changingPlace;
    public bool ShowPlaceFields => !ShowPlaceSummary;
    public string PlaceSummary => string.IsNullOrWhiteSpace(Address) ? LocationName : Address;
    public string EditorTitle => LocalizationResourceManager.Instance[IsTransfer
        ? IsExistingItem ? "KyotoVisitEditTransfer" : "KyotoVisitAddTransfer"
        : IsExistingItem ? "UXAuditEditEvent" : HasLinkedPlace ? "KyotoVisitTitle" : "UxAddToTrip"];
    public bool ReturnToDayReview { get; set; }
    public string SaveButtonText => LocalizationResourceManager.Instance[IsExistingItem ? "SetupSave"
        : IsTransfer ? "KyotoVisitSaveTransfer" : HasLinkedPlace ? "KyotoVisitSave" : "ItemAdd"];
    public string HeaderTitle => ShowTitleInput ? _existingItem?.Title ?? LocalizationResourceManager.Instance["ItemNewPlan"]
        : _recommendation?.Title ?? LocationName;
    public bool AllowsManualPlace => !sessionService.IsFreeMapPreview;
    public bool ShowTitleSection => AllowsManualPlace || HasLinkedPlace;
    public string PlacePlaceholder => LocalizationResourceManager.Instance[AllowsManualPlace
        ? "UxPlaceOptional" : "ItemFindFreePlace"];

    [RelayCommand]
    private void ChangePlace()
    {
        // Opening the fields alone must not detach the original recommendation.
        _changingPlace = true;
        OnPropertyChanged(nameof(ShowPlaceSummary));
        OnPropertyChanged(nameof(ShowPlaceFields));
    }

    private void RefreshPlacePresentation()
    {
        _changingPlace = false;
        OnPropertyChanged(nameof(EditorTitle));
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(ShowTitleSection));
        OnPropertyChanged(nameof(IsNewItem));
        OnPropertyChanged(nameof(IsExistingItem));
        OnPropertyChanged(nameof(SaveButtonText));
        OnPropertyChanged(nameof(CanSearchPlaces));
        OnPropertyChanged(nameof(ShowTitleInput));
        OnPropertyChanged(nameof(HasLinkedPlace));
        OnPropertyChanged(nameof(ShowPlaceSummary));
        OnPropertyChanged(nameof(ShowPlaceFields));
        OnPropertyChanged(nameof(PlaceSummary));
    }
    public string TitleText { get => _titleText; set => SetProperty(ref _titleText, value); }
    public string LocationName
    {
        get => _locationName;
        set
        {
            if (SetProperty(ref _locationName, value) && !_applyingPlaceSelection)
            {
                ClearSelectedPlace();
                CancelPlaceSearch();
            }
        }
    }
    public string Address
    {
        get => _address;
        set
        {
            if (SetProperty(ref _address, value) && !_applyingPlaceSelection)
            {
                ClearSelectedPlace();
                CancelPlaceSearch();
            }
        }
    }
    public DateTime Date
    {
        get => _date;
        set
        {
            if (SetProperty(ref _date, value))
            {
                CancelPlaceSearch();
                RefreshCurrentCity();
                RefreshReminderPreview();
            }
        }
    }
    public DateTime MinimumDate { get => _minimumDate; private set => SetProperty(ref _minimumDate, value); }
    public DateTime MaximumDate { get => _maximumDate; private set => SetProperty(ref _maximumDate, value); }
    public string SelectedPeriod
    {
        get => _periods[_selectedPeriodIndex];
        set
        {
            var index = Array.IndexOf(_periods, value);
            if (index >= 0 && SetProperty(ref _selectedPeriodIndex, index))
                OnPropertyChanged(nameof(PeriodOptions));
        }
    }

    [RelayCommand]
    private void SelectPeriod(string key)
    {
        var index = Array.IndexOf(PeriodKeys, key);
        SelectedPeriod = _periods[index >= 0 ? index : Array.IndexOf(PeriodKeys, "afternoon")];
    }
    public bool UseExactTime
    {
        get => _useExactTime;
        set
        {
            if (!SetProperty(ref _useExactTime, IsTransfer || value)) return;
            if (!UseExactTime) ReminderEnabled = false;
            OnPropertyChanged(nameof(ShowStartTime));
            RefreshReminderPreview();
        }
    }
    public TimeSpan Time { get => _time; set { if (SetProperty(ref _time, value)) RefreshReminderPreview(); } }
    public string DurationMinutes { get => _durationMinutes; set => SetProperty(ref _durationMinutes, value); }
    public string Notes { get => _notes; set => SetProperty(ref _notes, value); }
    public string CurrentCity { get => _currentCity; private set => SetProperty(ref _currentCity, value); }
    public string? PlaceSearchMessage
    {
        get => _placeSearchMessage;
        private set
        {
            if (SetProperty(ref _placeSearchMessage, value))
            {
                OnPropertyChanged(nameof(HasPlaceSearchMessage));
            }
        }
    }
    public bool HasPlaceSearchMessage => !string.IsNullOrWhiteSpace(PlaceSearchMessage);
    public bool CanSearchPlaces => _recommendation is null && !_selectedCatalogId.HasValue
        && string.IsNullOrWhiteSpace(_selectedGooglePlaceId)
        && (_existingItem is null || _placeWasChanged);

    public async Task InitializeAsync(
        RecommendationDto recommendation,
        DateOnly? initialDate = null,
        TimeOnly? suggestedStartTime = null)
    {
        CancelPlaceSearch();
        _existingItem = null;
        IsTransfer = false;
        UseExactTime = false;
        SelectPeriod("afternoon");
        Notes = string.Empty;
        ReminderEnabled = false;
        SetTripTimeZone(null);
        _recommendation = recommendation;
        _selectedCatalogId = recommendation.Id == Guid.Empty ? null : recommendation.Id;
        _selectedGooglePlaceId = _selectedCatalogId.HasValue ? null : recommendation.ProviderPlaceId;
        _selectedPlaceCity = null;
        _placeWasChanged = false;
        _fallbackCity = recommendation.Neighborhood.Split(',')[0].Trim();
        _applyingPlaceSelection = true;
        TitleText = recommendation.Title;
        DurationMinutes = Math.Max(15, recommendation.SuggestedDurationMinutes).ToString(CultureInfo.InvariantCulture);
        _flexibility = ItineraryFlexibility.FixedByTraveler;
        LocationName = recommendation.Title;
        Address = recommendation.Neighborhood;
        _applyingPlaceSelection = false;
        RefreshPlacePresentation();
        var setup = await LoadSetupAsync();
        if (setup is not null)
        {
            // A map pin has no date. Match a whole city component to an actual trip leg,
            // without treating the destination ID (shared across Japan) as a city ID.
            var components = recommendation.Neighborhood.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var leg = _segments.FirstOrDefault(segment => components.Contains(segment.City.Trim(), StringComparer.OrdinalIgnoreCase));
            _selectedPlaceCity = leg?.City;
            var fallbackDate = leg?.StartsOn ?? setup.ArrivalDate ?? DateOnly.FromDateTime(DateTime.Today);
            var selectedDate = initialDate.HasValue
                && _segments.Any(segment => initialDate.Value >= segment.StartsOn && initialDate.Value <= segment.EndsOn)
                    ? initialDate.Value
                    : fallbackDate;
            Date = selectedDate.ToDateTime(TimeOnly.MinValue);
            if (_selectedGooglePlaceId is not null && _selectedPlaceCity is null)
                _selectedPlaceCity = SearchCities.FirstOrDefault(city => TextContains(recommendation.Neighborhood, city));
            RefreshCurrentCity();
        }

        if (suggestedStartTime.HasValue)
        {
            Time = suggestedStartTime.Value.ToTimeSpan();
            SelectPeriod(PeriodAt(suggestedStartTime.Value.Hour));
        }
    }

    private static string PeriodAt(int hour) => hour switch
    {
        < 12 => "morning",
        < 15 => "midday",
        < 19 => "afternoon",
        _ => "night"
    };

    public async Task InitializeManualAsync(DateOnly date, string periodKey)
    {
        CancelPlaceSearch();
        _existingItem = null;
        IsTransfer = false;
        UseExactTime = false;
        Notes = string.Empty;
        ReminderEnabled = false;
        SetTripTimeZone(null);
        _recommendation = null;
        _fallbackCity = string.Empty;
        _applyingPlaceSelection = true;
        TitleText = string.Empty;
        DurationMinutes = string.Empty;
        _flexibility = ItineraryFlexibility.FixedByTraveler;
        LocationName = string.Empty;
        Address = string.Empty;
        _applyingPlaceSelection = false;
        ClearSelectedPlace();
        Date = date.ToDateTime(TimeOnly.MinValue);
        SelectPeriod(periodKey);
        await LoadSetupAsync();
    }

    public async Task InitializeExistingAsync(ScheduleItemDto item)
    {
        CancelPlaceSearch();
        _existingItem = item;
        IsTransfer = !string.IsNullOrWhiteSpace(item.TransferDestinationCity);
        _selectedCatalogId = item.RecommendationId;
        _selectedPlaceCity = item.City;
        _placeWasChanged = false;
        SetTripTimeZone(null);
        _recommendation = null;
        _fallbackCity = item.City;
        _applyingPlaceSelection = true;
        TitleText = item.Title;
        LocationName = item.LocationName;
        Address = item.Address;
        _applyingPlaceSelection = false;
        _selectedGooglePlaceId = item.ItemSource == ItineraryItemSource.GooglePlace
            ? item.ProviderPlaceId
            : null;
        // Keep coordinate-only locations too (catalog suggestions need not have a Google ID).
        _selectedLatitude = item.Latitude;
        _selectedLongitude = item.Longitude;
        Notes = item.Notes;
        Date = item.Date.ToDateTime(TimeOnly.MinValue);
        SelectPeriod(item.EffectivePeriodKey);
        UseExactTime = item.HasExactTime;
        ReminderEnabled = ReservationReminderPolicy.IsEligible(item.Type, item.TimePrecision, item.PlanningKind, item.Flexibility, item.ReminderEnabled);
        Time = item.StartsAt.ToTimeSpan();
        ArrivalTime = (item.EndsAt ?? item.StartsAt.AddMinutes(item.DurationMinutes ?? 60)).ToTimeSpan();
        DurationMinutes = (item.DurationMinutes ?? (item.EndsAt.HasValue
            ? Math.Max(15, (int)(item.EndsAt.Value.ToTimeSpan() - item.StartsAt.ToTimeSpan()).TotalMinutes) : (int?)null))
            ?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _flexibility = item.Flexibility;
        RefreshPlacePresentation();
        if (await LoadSetupAsync() is not null && item.HasExactTime && !IsValidStart())
            ErrorMessage = LocalizationResourceManager.Instance["ItemUnknownTimeZone"];
    }

    private bool CurrentPlaceContext(long version) => !IsBusy && sessionService.CanEditItinerary
        && sessionService.ContextVersion == version && _editorContext.IsCurrent(version);

    private static bool IsCatalogSuggestion(PlaceSuggestionDto suggestion) =>
        suggestion.RecommendationId is { } id && id != Guid.Empty
        && string.Equals(suggestion.Provider, "YUKU", StringComparison.OrdinalIgnoreCase)
        && string.Equals(suggestion.PlaceId, $"yuku:{id:N}", StringComparison.OrdinalIgnoreCase);

    public async Task SearchPlaceSuggestionsAsync()
    {
        if (_applyingPlaceSelection) return;
        CancelPlaceSearch();
        var version = sessionService.ContextVersion;
        if (!CanSearchPlaces || !CurrentPlaceContext(version)) return;

        var query = NormalizeSearchText(LocationName);
        var cities = SearchCities;
        if (query.Length < 2) return;
        if (cities.Count == 0 || string.IsNullOrWhiteSpace(cities[0]))
        {
            PlaceSearchMessage = LocalizationResourceManager.Instance["ItemPlaceCityMissing"];
            return;
        }

        using var operation = new CancellationTokenSource();
        _placeSearch = operation;
        var sessionToken = _placeSessionToken;
        var locale = CultureInfo.CurrentUICulture.Name;
        var free = sessionService.IsFreeMapPreview;
        var emptyKey = free ? "MapSearchEmpty" : "ItemPlaceNoResults";
        var unavailableKey = free ? "MapSearchFailed" : "ItemPlaceUnavailable";
        bool Current() => !operation.IsCancellationRequested && ReferenceEquals(_placeSearch, operation)
            && CurrentPlaceContext(version) && _placeSessionToken == sessionToken
            && CultureInfo.CurrentUICulture.Name == locale && NormalizeSearchText(LocationName) == query
            && SearchCities.SequenceEqual(cities);
        try
        {
            var cached = await bootstrapStore.GetCachedAsync(cancellationToken: operation.Token);
            if (!Current()) return;
            // The Free bootstrap contains the full preview selection for this session and trip.
            IEnumerable<RecommendationDto> catalog = cached?.Value.Recommendations ?? [];
            if (free && cached is not null)
                catalog = catalog.Where(place => cached.Value.CatalogAvailable
                    && place.DestinationId == cached.Value.Destination.Id
                    && CatalogAccess.Allows(null, place));
            var matches = CatalogSearch.Suggest(catalog, query, cities, PlaceAutocompleteMode.Place);
            foreach (var match in matches) PlaceSuggestions.Add(match);
            if (matches.Count > 0) return;

            if (cached?.Value.CatalogAvailable == false)
            {
                PlaceSearchMessage = LocalizationResourceManager.Instance[unavailableKey];
                return;
            }
            if ((free && cached is not null) || query.Length is < 3 or > 200 || cities.Count > PlaceAutocompleteRequest.MaxCities
                || cities.Any(city => city.Length > 120) || !sessionService.CanSearchGooglePlaces)
            {
                PlaceSearchMessage = LocalizationResourceManager.Instance[emptyKey];
                return;
            }

            await Task.Delay(350, operation.Token);
            if (!Current() || !sessionService.CanSearchGooglePlaces) return;
            var cacheKey = $"{version}:{sessionToken}:{locale}:{string.Join("|", cities)}:{query.ToUpperInvariant()}";
            if (!_placeSuggestionCache.TryGetValue(cacheKey, out var results))
            {
                var token = await sessionService.GetTokenAsync();
                if (string.IsNullOrWhiteSpace(token) || !Current() || !sessionService.CanSearchGooglePlaces) return;
                var suggestions = await apiClient.AutocompletePlacesAsync(token, new PlaceAutocompleteRequest(
                    query, cities[0], sessionToken, locale, PlaceAutocompleteMode.Place, cities), operation.Token);
                if (!Current() || !sessionService.CanSearchGooglePlaces) return;
                results = suggestions.Where(item => !free || IsCatalogSuggestion(item))
                    .DistinctBy(item => item.PlaceId).ToList();
                // Catalog results must be revalidated against the active grants on the next search.
                if (results.Count > 0 && results.All(item => !item.RecommendationId.HasValue))
                {
                    if (_placeSuggestionCache.Count >= 20) _placeSuggestionCache.Remove(_placeSuggestionCache.Keys.First());
                    _placeSuggestionCache[cacheKey] = results;
                }
            }

            foreach (var result in results.GroupBy(item => item.City)
                .SelectMany(group => group.Take(cities.Count > 1 ? 4 : 8)))
                PlaceSuggestions.Add(result);
            if (PlaceSuggestions.Count == 0) PlaceSearchMessage = LocalizationResourceManager.Instance[emptyKey];
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception)
        {
            if (Current()) PlaceSearchMessage = LocalizationResourceManager.Instance[unavailableKey];
        }
        finally
        {
            if (ReferenceEquals(_placeSearch, operation)) _placeSearch = null;
        }
    }

    public async Task SelectPlaceAsync(PlaceSuggestionDto suggestion)
    {
        var version = sessionService.ContextVersion;
        if (!CurrentPlaceContext(version) || !PlaceSuggestions.Any(item => ReferenceEquals(item, suggestion))
            || (sessionService.IsFreeMapPreview && !IsCatalogSuggestion(suggestion))) return;
        CancelPlaceSearch(clearSuggestions: false);

        void CommitSelection(string name, string address, decimal? latitude, decimal? longitude, string? googlePlaceId)
        {
            _selectedPlaceCity = suggestion.City
                ?? SearchCities.FirstOrDefault(city => TextContains(suggestion.Address, city)) ?? CurrentCity;
            _placeWasChanged = true;
            _recommendation = null;
            _selectedCatalogId = suggestion.RecommendationId;
            _selectedGooglePlaceId = googlePlaceId;
            _selectedLatitude = latitude;
            _selectedLongitude = longitude;
            _applyingPlaceSelection = true;
            try
            {
                LocationName = name;
                Address = address;
                TitleText = name;
            }
            finally { _applyingPlaceSelection = false; }
            RefreshPlacePresentation();
            PlaceSuggestions.Clear();
            PlaceSearchMessage = null;
        }

        if (suggestion.RecommendationId.HasValue || suggestion.Provider.Equals("YUKU", StringComparison.OrdinalIgnoreCase))
        {
            CommitSelection(suggestion.Name, suggestion.Address, suggestion.Latitude, suggestion.Longitude, null);
            return;
        }
        if (!sessionService.CanSearchGooglePlaces) return;
        var sessionToken = _placeSessionToken;
        var locale = CultureInfo.CurrentUICulture.Name;
        using var operation = new CancellationTokenSource();
        _placeSearch = operation;
        bool Current() => !operation.IsCancellationRequested && ReferenceEquals(_placeSearch, operation)
            && CurrentPlaceContext(version) && sessionService.CanSearchGooglePlaces
            && _placeSessionToken == sessionToken && CultureInfo.CurrentUICulture.Name == locale;
        try
        {
            var token = await sessionService.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token) || !Current()) return;
            var place = await apiClient.GetPlaceDetailsAsync(token, new PlaceDetailsRequest(
                suggestion.PlaceId, sessionToken, locale), operation.Token);
            if (!Current()) return;
            if (place is null)
            {
                PlaceSearchMessage = LocalizationResourceManager.Instance["ItemPlaceDetailUnavailable"];
                return;
            }
            CommitSelection(place.Title, place.Neighborhood, place.Latitude, place.Longitude,
                place.ProviderPlaceId ?? suggestion.PlaceId);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception)
        {
            if (Current()) PlaceSearchMessage = LocalizationResourceManager.Instance["ItemPlaceDetailUnavailable"];
        }
        finally
        {
            if (ReferenceEquals(_placeSearch, operation))
            {
                _placeSessionToken = Guid.NewGuid().ToString();
                _placeSearch = null;
            }
        }
    }

    public void CancelPlaceSearches() => CancelPlaceSearch();

    [RelayCommand]
    private Task SaveAsync() => LoadAsync(async ct =>
    {
        CancelPlaceSearch();
        if (!AllowsManualPlace && (_selectedCatalogId is null || _selectedCatalogId == Guid.Empty))
        {
            PlaceSearchMessage = LocalizationResourceManager.Instance["ItemChooseFreePlace"];
            return;
        }
        if (string.IsNullOrWhiteSpace(TitleText))
        {
            ErrorMessage = LocalizationResourceManager.Instance["ItemNameRequired"];
            return;
        }
        var version = sessionService.ContextVersion;
        var token = await sessionService.GetTokenAsync();
        if (string.IsNullOrWhiteSpace(token) || version != sessionService.ContextVersion) return;
        if (!_editorContext.IsCurrent(version))
        {
            ErrorMessage = LocalizationResourceManager.Instance["ItemReopenEditor"];
            return;
        }
        RequireEditAccess();
        if (UseExactTime && !IsValidStart())
        {
            ErrorMessage = LocalizationResourceManager.Instance["ItemUnknownTimeZone"];
            return;
        }
        var periodKey = IsTransfer ? PeriodAt(Time.Hours) : PeriodKeys[_selectedPeriodIndex];
        Guid? recommendationId = _selectedCatalogId ?? (_recommendation is not null && _recommendation.Id != Guid.Empty
            ? _recommendation.Id
            : _placeWasChanged ? null : _existingItem?.RecommendationId);
        int? duration;
        if (IsTransfer)
        {
            if (!CanChooseTransfer)
            {
                ErrorMessage = LocalizationResourceManager.Instance["ItemTransferDayInvalid"];
                return;
            }
            if (!IsValidArrival())
            {
                ErrorMessage = LocalizationResourceManager.Instance["ItemTransferTimeInvalid"];
                return;
            }
            duration = (int)(ArrivalTime - Time).TotalMinutes;
        }
        else if (!ItineraryDurationInput.TryParse(DurationMinutes, out duration))
        {
            ErrorMessage = LocalizationResourceManager.Instance["ItemDurationInvalid"];
            return;
        }
        var startsAt = UseExactTime ? TimeOnly.FromTimeSpan(Time) : (TimeOnly?)null;
        var mutation = new ItineraryItemMutationRequest(
            recommendationId,
            recommendationId.HasValue ? null : _selectedGooglePlaceId, TitleText.Trim(), DateOnly.FromDateTime(Date), periodKey,
            UseExactTime, startsAt, duration.HasValue ? startsAt?.AddMinutes(duration.Value) : null,
            IsTransfer ? _transferRoute[0] : _selectedPlaceCity ?? (recommendationId.HasValue ? _recommendation?.Neighborhood.Split(',')[0] ?? CurrentCity : CurrentCity),
            LocationName, Address,
            Notes, _recommendation?.Latitude ?? _selectedLatitude, _recommendation?.Longitude ?? _selectedLongitude,
            _revision, _existingItem is null ? string.Empty : Guid.NewGuid().ToString("N"),
            Flexibility: IsTransfer ? ItineraryFlexibility.FixedByTraveler : _flexibility, DurationMinutes: duration,
            ReminderEnabled: CanChooseReminder && ReminderEnabled, TimeZoneId: UseExactTime ? ReservationTimeZone : null,
            PreservePersonalNotes: _existingItem is not null, TransferDestinationCity: IsTransfer ? _transferRoute[1] : null);
        var editing = _existingItem?.Id;
        ItineraryItemMutationResponse? result;
        try
        {
            result = await _editorContext.SubmitAsync(mutation, editing is null, sessionService, drafts,
                SaveMutationAsync, () => Shell.Current.DisplayAlertAsync(
                    LocalizationResourceManager.Instance["CalendarOverlapTitle"],
                    string.Format(CultureInfo.CurrentUICulture,
                        LocalizationResourceManager.Instance["CalendarOverlapMessage"], mutation.Title),
                    LocalizationResourceManager.Instance["CommonSave"],
                    LocalizationResourceManager.Instance["CommonCancel"]), ct);
        }
        catch (DayPlannerStorageException)
        {
            if (version == sessionService.ContextVersion && !ct.IsCancellationRequested)
                ErrorMessage = LocalizationResourceManager.Instance["ItemCreationStorageFailed"];
            return;
        }
        if (version != sessionService.ContextVersion || !_editorContext.IsCurrent(version) || result?.HasOverlap == true) return;

        if (result is null || !result.Success)
        {
            if (result is not null && result.Revision != _revision)
            {
                var currentSchedule = await apiClient.GetScheduleAsync(token, ct);
                if (!_editorContext.IsCurrent(sessionService.ContextVersion)) return;
                if (currentSchedule is not null)
                {
                    await bootstrapStore.ApplyConfirmedAsync(sessionService.ContextVersion, currentSchedule.Revision, async () =>
                    {
                        if (!await bootstrapStore.ReplaceScheduleAsync(currentSchedule, ct)
                            || !_editorContext.IsCurrent(sessionService.ContextVersion)) return false;
                        await builderTripStore.UpdateRevisionAsync(currentSchedule.Revision, ct);
                        return _editorContext.IsCurrent(sessionService.ContextVersion);
                    });
                    if (!_editorContext.IsCurrent(sessionService.ContextVersion)) return;
                }
                _revision = currentSchedule?.Revision ?? result.Revision;
            }
            ErrorMessage = string.IsNullOrWhiteSpace(result?.Message) ? LocalizationResourceManager.Instance["ItemSaveFailed"] : result.Message;
            return;
        }
        _revision = result.Revision;
        var savedVersion = sessionService.ContextVersion;
        await bootstrapStore.ApplyConfirmedAsync(savedVersion, result.Revision, async () =>
        {
            await todayStore.InvalidateAllAsync();
            if (savedVersion != sessionService.ContextVersion || result.Item is null
                || !await bootstrapStore.UpsertScheduleItemAsync(result.Item, result.Revision, ct)
                || savedVersion != sessionService.ContextVersion) return false;
            await builderTripStore.UpdateRevisionAsync(result.Revision, ct);
            return savedVersion == sessionService.ContextVersion;
        });
        if (!_editorContext.IsCurrent(sessionService.ContextVersion) || ct.IsCancellationRequested) return;
        mapViewModel.ResetSelection();
        if (ReturnToDayReview && Shell.Current.Navigation.NavigationStack.Reverse().Skip(1).FirstOrDefault() is DayConflictPage)
        {
            await Shell.Current.GoToAsync("..");
            return;
        }
        await Shell.Current.Navigation.PopToRootAsync(animated: false);
        await Shell.Current.GoToAsync("//main/schedule", new ShellNavigationQueryParameters
        {
            ["InitialDate"] = mutation.Date
        });

        void RequireEditAccess()
        {
            if (!sessionService.CanEditItinerary)
                throw new InvalidOperationException(LocalizationResourceManager.Instance["ItemEditingUnavailable"]);
        }

        Task<ItineraryItemMutationResponse?> SaveMutationAsync(ItineraryItemMutationRequest request)
        {
            // Permission can expire during draft persistence or overlap confirmation.
            RequireEditAccess();
            return editing is { } id
                ? apiClient.UpdateItineraryItemAsync(token, id, request, ct)
                : apiClient.CreateItineraryItemAsync(token, request, ct);
        }
    });

    [RelayCommand]
    private async Task CancelAsync()
    {
        CancelLoading();
        CancelPlaceSearch();
        if (ReturnToDayReview && Shell.Current.Navigation.NavigationStack.Reverse().Skip(1).FirstOrDefault() is DayConflictPage)
        {
            await Shell.Current.GoToAsync("..");
            return;
        }
        await Shell.Current.Navigation.PopToRootAsync(animated: false);
    }

    private async Task<BuilderTripSetupDto?> LoadSetupAsync()
    {
        var version = sessionService.ContextVersion;
        var tripId = sessionService.CurrentTripId;
        BuilderTripSetupDto? setup;
        try
        {
            // An offline/cached setup may predate changes from Today or Assistant.
            setup = await _editorContext.LoadAsync(version, tripId, async () =>
            {
                var token = await sessionService.GetTokenAsync();
                return string.IsNullOrWhiteSpace(token) ? null : await apiClient.GetBuilderTripSetupAsync(token);
            }, () => sessionService.ContextVersion);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            ErrorMessage = LocalizationResourceManager.Instance["ItemRefreshFailed"];
            return null;
        }
        if (setup is null)
        {
            ErrorMessage = LocalizationResourceManager.Instance["ItemLoadFailed"];
            return null;
        }
        SetTripTimeZone(setup.TimeZoneId);
        TripDestination = setup.Schedule?.DestinationName ?? setup.Destination;
        if (string.Equals(TripDestination, "Japan", StringComparison.OrdinalIgnoreCase))
            TripDestination = LocalizationResourceManager.Instance["AssistantDestinationFallback"];
        _segments = setup?.Segments ?? [];
        if (setup?.ArrivalDate is { } arrivalDate)
        {
            MinimumDate = arrivalDate.ToDateTime(TimeOnly.MinValue);
            MaximumDate = (setup.DepartureDate ?? arrivalDate).ToDateTime(TimeOnly.MinValue);
        }
        RefreshCurrentCity();
        RefreshReminderPreview();
        if (CanSearchPlaces && string.IsNullOrWhiteSpace(_selectedGooglePlaceId)
            && !_selectedLatitude.HasValue && NormalizeSearchText(LocationName).Length >= 2)
            await SearchPlaceSuggestionsAsync();
        return setup;
    }

    private void RefreshCurrentCity()
    {
        var date = DateOnly.FromDateTime(Date);
        _transferRoute = TripCityScope.TransferRoute(_segments, date);
        var cities = TripCityScope.ForDate(_segments, date);
        CurrentCity = cities.FirstOrDefault(city => string.Equals(city, _selectedPlaceCity, StringComparison.OrdinalIgnoreCase))
            ?? cities.FirstOrDefault() ?? _fallbackCity;
        NotifyTransferDay();
    }

    private void CancelPlaceSearch(bool clearSuggestions = true)
    {
        _placeSearch?.Cancel();
        _placeSearch = null;
        if (clearSuggestions) PlaceSuggestions.Clear();
        PlaceSearchMessage = null;
    }

    private void ClearSelectedPlace()
    {
        _selectedCatalogId = null;
        _recommendation = null;
        _selectedPlaceCity = null;
        _placeWasChanged = true;
        _selectedGooglePlaceId = null;
        _selectedLatitude = null;
        _selectedLongitude = null;
        RefreshPlacePresentation();
    }

    private static string NormalizeSearchText(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool TextContains(string value, string query) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(
            value, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}

public sealed record VisitPeriodOption(int ColumnIndex, string Key, string Label, bool IsSelected)
{
    public string AccessibilityLabel => IsSelected
        ? string.Format(LocalizationResourceManager.Instance["PlannerDurationSelected"], Label)
        : Label;
}
