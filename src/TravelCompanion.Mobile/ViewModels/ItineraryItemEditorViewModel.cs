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
    ILocalReservationNotifications notifications,
    FavoritesService? favorites = null,
    TimeProvider? clock = null,
    TripDocumentAttachmentService? attachments = null,
    ReservationDocumentLinkStore? documentLinks = null) : ViewModelBase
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
        : string.Format(CultureInfo.CurrentUICulture, LocalizationResourceManager.Instance["ItemTimeZone"], ReservationTimeZone);

    private void SetTripTimeZone(string? zone)
    {
        _tripTimeZone = zone;
        if (zone is null)
        {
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
        if (!UseExactTime || !ReminderEnabled) { ReminderPreview = string.Empty; return; }
        if (!IsValidStart()) { ReminderPreview = LocalizationResourceManager.Instance["ItemUnknownTimeZone"]; return; }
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
    private bool _fromBookings;
    private bool _isPersonalReservation;
    private string _confirmationCode = string.Empty;
    private bool _attachReceipt;
    public bool CanToggleReservation => !_fromBookings && (_existingItem?.CanEditPersonalEvent ?? true);
    public bool ShowPeriod => !IsTransfer && !UseExactTime;
    public bool IsPersonalReservation
    {
        get => _isPersonalReservation;
        set
        {
            if (!SetProperty(ref _isPersonalReservation, value)) return;
            OnPropertyChanged(nameof(ShowPeriod));
            OnPropertyChanged(nameof(Subtitle));
            OnPropertyChanged(nameof(ShowTitleInput));
            OnPropertyChanged(nameof(PlacePlaceholder));
            OnPropertyChanged(nameof(HeaderTitle));
            if (RequiresFreePlace) CancelPlaceSearch();
        }
    }
    public string ConfirmationCode { get => _confirmationCode; set => SetProperty(ref _confirmationCode, value); }
    public bool AttachReceipt { get => _attachReceipt; set => SetProperty(ref _attachReceipt, value); }
    private bool RequiresFreePlace => IsNewItem && IsPersonalReservation && sessionService.IsFreeMapPreview;

    private void InitializeBooking(bool fromBookings = false)
    {
        _fromBookings = fromBookings;
        IsPersonalReservation = fromBookings || _existingItem?.PlanningKind == ScheduleItemKind.TravelerReservation;
        ConfirmationCode = IsPersonalReservation ? _existingItem?.ConfirmationCode ?? string.Empty : string.Empty;
        AttachReceipt = false;
        OnPropertyChanged(nameof(CanToggleReservation));
    }
    [RelayCommand]
    private async Task OpenJournalAsync(CancellationToken ct)
    {
        if (_existingItem is null) return;
        var store = MauiProgram.Services.GetRequiredService<JournalStore>();
        var scope = store.Scope();
        var item = _existingItem;
        JournalMemory memory;
        try { memory = await store.OpenActivityAsync(scope, item, ct); }
        catch (OperationCanceledException) { return; }
        if (!store.IsCurrent(scope) || !ReferenceEquals(item, _existingItem)) return;
        await Shell.Current.Navigation.PushModalAsync(new Pages.JournalMemoryPage(scope, memory, _existingItem));
    }
    private IReadOnlyList<BuilderTripSetupSegmentDto> _segments = [];
    private IReadOnlyList<string> _transferRoute = [];
    private bool _isTransfer;
    private TimeSpan _arrivalTime = new(16, 0, 0);
    public bool CanChooseTransfer => _transferRoute.Count == 2;
    public bool IsOrdinaryPlan => !IsTransfer;
    public bool ShowTransferTimes => IsTransfer && CanChooseTransfer;
    public bool ShowStartTime => UseExactTime && !TransferDayInvalid;
    public bool TransferDayInvalid => IsTransfer && !CanChooseTransfer;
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
            if (value) UseExactTime = true;
            OnPropertyChanged(nameof(IsOrdinaryPlan));
            OnPropertyChanged(nameof(ShowPeriod));
            NotifyTransferDay();
            RefreshReminderPreview();
        }
    }
    public TimeSpan ArrivalTime { get => _arrivalTime; set => SetProperty(ref _arrivalTime, value); }

    private void NotifyTransferDay()
    {
        OnPropertyChanged(nameof(CanChooseTransfer));
        OnPropertyChanged(nameof(TransferChoiceLabel));
        OnPropertyChanged(nameof(ShowTransferTimes));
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
    private readonly Dictionary<string, IReadOnlyList<PlaceSuggestionDto>> _placeSuggestionCache = new(StringComparer.Ordinal);

    public IReadOnlyList<string> Periods => _periods;
    public ObservableCollection<PlaceSuggestionDto> PlaceSuggestions { get; } = [];
    public bool ShowTitleInput => !RequiresFreePlace && _recommendation is null && !_selectedCatalogId.HasValue && string.IsNullOrWhiteSpace(_selectedGooglePlaceId);
    public string EditorTitle => Text(_fromBookings ? "BookingCreate" : IsNewItem ? "UxAddToTrip" : "UXAuditEditEvent");
    public bool ReturnToDayReview { get; set; }
    public string SaveButtonText => Text(_fromBookings ? "CommonSave" : IsNewItem ? "ItemAdd" : "SetupSave");
    public string PlacePlaceholder => Text(RequiresFreePlace ? "BookingPlace" : "UxPlaceOptional");
    public string HeaderTitle => _fromBookings && !_selectedCatalogId.HasValue && string.IsNullOrWhiteSpace(_selectedGooglePlaceId) ? Text("BookingNew")
        : ShowTitleInput ? _existingItem?.Title ?? LocalizationResourceManager.Instance["ItemNewPlan"]
        : _recommendation?.Title ?? LocationName;
    public string Subtitle => RequiresFreePlace ? Text("BookingFreePlace")
        : _fromBookings ? Text("BookingInItinerary")
        : IsExistingItem ? LocalizationResourceManager.Instance["ItemEditHint"]
        : _recommendation?.Neighborhood ?? LocalizationResourceManager.Instance["ItemNewHint"];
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
                if (IsPlaceSheet) RefreshSlots();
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
            if (index >= 0 && SetProperty(ref _selectedPeriodIndex, index) && !UseExactTime)
                Time = DayAgenda.PeriodStart(PeriodKeys[index]);
        }
    }

    private void SelectPeriod(string key)
    {
        var index = Array.IndexOf(PeriodKeys, key);
        SetProperty(ref _selectedPeriodIndex, index >= 0 ? index : Array.IndexOf(PeriodKeys, "afternoon"), nameof(SelectedPeriod));
    }
    public bool UseExactTime
    {
        get => _useExactTime;
        set
        {
            if (!SetProperty(ref _useExactTime, IsTransfer || value)) return;
            OnPropertyChanged(nameof(ShowStartTime));
            OnPropertyChanged(nameof(ShowPeriod));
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
        InitializeBooking();
        IsTransfer = false;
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
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(EditorTitle));
        OnPropertyChanged(nameof(IsNewItem)); OnPropertyChanged(nameof(IsExistingItem));
        OnPropertyChanged(nameof(SaveButtonText));
        OnPropertyChanged(nameof(CanSearchPlaces));
        OnPropertyChanged(nameof(ShowTitleInput));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(CanSearchPlaces));
        var setup = await LoadSetupAsync();
        if (setup is not null)
        {
            var fallbackDate = setup.ArrivalDate ?? DateOnly.FromDateTime(DateTime.Today);
            var selectedDate = initialDate.HasValue
                && _segments.Any(segment => initialDate.Value >= segment.StartsOn && initialDate.Value <= segment.EndsOn)
                    ? initialDate.Value
                    : fallbackDate;
            Date = selectedDate.ToDateTime(TimeOnly.MinValue);
            if (_selectedGooglePlaceId is not null)
                _selectedPlaceCity = SearchCities.FirstOrDefault(city => TextContains(recommendation.Neighborhood, city));
        }

        if (suggestedStartTime.HasValue)
        {
            UseExactTime = true;
            Time = suggestedStartTime.Value.ToTimeSpan();
            SelectPeriod(DayAgenda.PeriodAt(suggestedStartTime.Value.Hour));
        }
    }

    public Task InitializeReservationAsync(DateOnly? date) =>
        InitializeManualAsync(date ?? DateOnly.FromDateTime(DateTime.Today), "afternoon", fromBookings: true);

    public async Task InitializeManualAsync(DateOnly date, string periodKey, bool fromBookings = false, DayGap? gap = null)
    {
        CancelPlaceSearch();
        _requestedGap = gap;
        _existingItem = null;
        InitializeBooking(fromBookings);
        IsTransfer = false;
        UseExactTime = fromBookings;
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
        Time = DayAgenda.PeriodStart(PeriodKeys[_selectedPeriodIndex]);
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(EditorTitle));
        OnPropertyChanged(nameof(IsNewItem)); OnPropertyChanged(nameof(IsExistingItem));
        OnPropertyChanged(nameof(SaveButtonText));
        OnPropertyChanged(nameof(CanSearchPlaces));
        OnPropertyChanged(nameof(ShowTitleInput));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(CanSearchPlaces));
        var setup = await LoadSetupAsync();
        if (setup is not null && fromBookings)
        {
            var selected = date.ToDateTime(TimeOnly.MinValue);
            Date = selected >= MinimumDate && selected <= MaximumDate ? selected : MinimumDate;
        }
        else if (setup?.Schedule is { } schedule && !UseExactTime && date == DateOnly.FromDateTime(Date)
            && DayAgenda.Gaps(schedule, date, Now).FirstOrDefault(g => g.Period == PeriodKeys[_selectedPeriodIndex]
                && (gap is null || g.End == gap.End && g.Start >= gap.Start)) is { } available)
        {
            Time = available.Start.TimeOfDay;
            if (gap is not null)
            {
                UseExactTime = true;
                DurationMinutes = Math.Min(60, (int)(available.End - available.Start).TotalMinutes).ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    public async Task InitializeExistingAsync(ScheduleItemDto item)
    {
        CancelPlaceSearch();
        _existingItem = item;
        InitializeBooking();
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
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(EditorTitle));
        OnPropertyChanged(nameof(IsNewItem)); OnPropertyChanged(nameof(IsExistingItem));
        OnPropertyChanged(nameof(SaveButtonText));
        OnPropertyChanged(nameof(CanSearchPlaces));
        OnPropertyChanged(nameof(ShowTitleInput));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(CanSearchPlaces));
        if (await LoadSetupAsync() is not null && item.HasExactTime && !IsValidStart())
            ErrorMessage = LocalizationResourceManager.Instance["ItemUnknownTimeZone"];
    }

    private bool CurrentPlaceContext(long version) => sessionService.HasSession && sessionService.HasKnownValidAccess
        && sessionService.ContextVersion == version && _editorContext.IsCurrent(version);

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
        bool Current() => !operation.IsCancellationRequested && ReferenceEquals(_placeSearch, operation)
            && CurrentPlaceContext(version) && _placeSessionToken == sessionToken
            && CultureInfo.CurrentUICulture.Name == locale && NormalizeSearchText(LocationName) == query
            && SearchCities.SequenceEqual(cities);
        try
        {
            var cached = await bootstrapStore.GetCachedAsync(cancellationToken: operation.Token);
            if (!Current()) return;
            var matches = CatalogSearch.Suggest(cached?.Value.Recommendations ?? [], query, cities, PlaceAutocompleteMode.Place);
            foreach (var match in matches) PlaceSuggestions.Add(match);
            if (matches.Count > 0) return;

            if (cached?.Value.CatalogAvailable == false)
            {
                PlaceSearchMessage = LocalizationResourceManager.Instance["ItemPlaceUnavailable"];
                return;
            }
            if (RequiresFreePlace || query.Length is < 3 or > 200 || cities.Count > PlaceAutocompleteRequest.MaxCities
                || cities.Any(city => city.Length > 120) || !sessionService.CanSearchGooglePlaces)
            {
                PlaceSearchMessage = LocalizationResourceManager.Instance["ItemPlaceNoResults"];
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
                results = suggestions.DistinctBy(item => item.PlaceId).ToList();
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
            if (PlaceSuggestions.Count == 0) PlaceSearchMessage = LocalizationResourceManager.Instance["ItemPlaceNoResults"];
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception)
        {
            if (Current()) PlaceSearchMessage = LocalizationResourceManager.Instance["ItemPlaceUnavailable"];
        }
        finally
        {
            if (ReferenceEquals(_placeSearch, operation)) _placeSearch = null;
        }
    }

    public async Task SelectPlaceAsync(PlaceSuggestionDto suggestion)
    {
        var version = sessionService.ContextVersion;
        if (!CurrentPlaceContext(version) || !PlaceSuggestions.Any(item => ReferenceEquals(item, suggestion))) return;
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
            OnPropertyChanged(nameof(HeaderTitle));
            OnPropertyChanged(nameof(EditorTitle));
            OnPropertyChanged(nameof(IsNewItem)); OnPropertyChanged(nameof(IsExistingItem));
            OnPropertyChanged(nameof(SaveButtonText));
            OnPropertyChanged(nameof(CanSearchPlaces));
            OnPropertyChanged(nameof(ShowTitleInput));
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
        if (_closed || IsPlaceSheet && !PlaceSessionCurrent) return;
        if (_existingItem is { CanEditPersonalEvent: false })
        {
            ErrorMessage = Text("ItemEditingUnavailable");
            return;
        }
        if (RequiresFreePlace && !_selectedCatalogId.HasValue)
        {
            ErrorMessage = Text("BookingFreePlace");
            return;
        }
        if (IsPersonalReservation && !TravelerReservationPolicy.IsValidCode(ConfirmationCode))
        {
            ErrorMessage = Text("BookingInvalidCode");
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
        var periodKey = UseExactTime ? DayAgenda.PeriodAt(Time.Hours) : PeriodKeys[_selectedPeriodIndex];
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
            if (ArrivalTime <= Time || ArrivalTime >= TimeSpan.FromDays(1)
                || ArrivalTime.Ticks % TimeSpan.TicksPerMinute != 0 || Time.Ticks % TimeSpan.TicksPerMinute != 0
                || !ReservationLocalTime.ConvertStart(DateOnly.FromDateTime(Date), TimeOnly.FromTimeSpan(ArrivalTime),
                    ReservationTimeZone, TimeZoneInfo.Utc).HasValue)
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
            ReminderEnabled: UseExactTime && ReminderEnabled, TimeZoneId: UseExactTime ? ReservationTimeZone : null,
            PreservePersonalNotes: _existingItem is not null, TransferDestinationCity: IsTransfer ? _transferRoute[1] : null,
            IsPersonalReservation: IsPersonalReservation ? true : _existingItem?.PlanningKind == ScheduleItemKind.TravelerReservation ? false : null,
            ConfirmationCode: IsPersonalReservation ? ConfirmationCode.Trim() : null)
            { ExpectedTripId = sessionService.CurrentTripId };
        var attachReceipt = IsPersonalReservation && AttachReceipt;
        if (IsPlaceSheet && !ValidateSlot(mutation)) return;
        var editing = _existingItem?.Id;
        ItineraryItemMutationResponse? result;
        try
        {
            result = await _editorContext.SubmitAsync(mutation, editing is null, sessionService, drafts,
                SaveMutationAsync, () => IsPlaceSheet ? Task.FromResult(false) : Shell.Current.DisplayAlertAsync(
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
        catch (Exception ex) when (IsPlaceSheet && _attempt is not null && IsConnectionError(ex))
        {
            if (PlaceSessionCurrent && !ct.IsCancellationRequested) ErrorMessage = Text("VisitPending");
            return;
        }
        bool Current() => !_closed && !ct.IsCancellationRequested && version == sessionService.ContextVersion
            && _editorContext.IsCurrent(version) && sessionService.CanEditItinerary && !sessionService.MustChangePassword
            && mutation.ExpectedTripId == sessionService.CurrentTripId && (!IsPlaceSheet || PlaceSessionCurrent);
        if (!Current()) return;
        if (IsPlaceSheet && result is null)
        {
            ErrorMessage ??= Text(_attempt is not null ? "VisitPending" : "ItemSaveFailed");
            return;
        }
        if (IsPlaceSheet && result is { Success: false })
        {
            await ReloadSlotsAsync(ct);
            if (Current()) ErrorMessage = Text(result.HasOverlap ? "VisitSlotTaken" : "VisitScheduleChanged");
            return;
        }
        if (result?.HasOverlap == true) return;

        if (result is null || !result.Success)
        {
            if (result is not null && result.Revision != _revision)
            {
                var currentSchedule = (await apiClient.GetBuilderTripSetupAsync(token, ct))?.Schedule;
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
        if (IsPlaceSheet && (result.Item is null || result.Item.Id == Guid.Empty || !result.Item.IsTravelerOwned))
        {
            ErrorMessage = Text("ItemSaveFailed");
            return;
        }
        _revision = result.Revision;
        var savedVersion = sessionService.ContextVersion;
        await bootstrapStore.ApplyConfirmedAsync(savedVersion, result.Revision, async () =>
        {
            await todayStore.InvalidateAllAsync();
            if (!Current() || result.Item is null) return false;
            if (result.CreationRevision is { } created && created != result.Revision)
            {
                var latest = (await apiClient.GetBuilderTripSetupAsync(token, ct))?.Schedule;
                if (!Current() || latest is null || latest.TripId != mutation.ExpectedTripId || latest.Revision < result.Revision
                    || !await bootstrapStore.ReplaceScheduleAsync(latest, ct)) return false;
            }
            else
            {
                // Publishing the new agenda may immediately close the map's quick-add sheet.
                if (editing is null && _recommendation is not null)
                    RecentItineraryAddition.Remember(sessionService, result.Item, result.Revision);
                if (!await bootstrapStore.UpsertScheduleItemAsync(result.Item, result.Revision, ct)) return false;
            }
            if (!Current()) return false;
            await builderTripStore.UpdateRevisionAsync(result.Revision, ct);
            return Current();
        });
        if (!Current()) return;
        if (editing is null)
        {
            await apiClient.NotifyItineraryChangedAsync();
            if (!Current()) return;
        }
        mapViewModel.ResetSelection();
        if (mutation.IsPersonalReservation == true)
        {
            _closed = true;
            if (result.Item is not { PlanningKind: ScheduleItemKind.TravelerReservation } saved || saved.Id == Guid.Empty)
                await Shell.Current.DisplayAlertAsync(Text("BookingTitle"), Text("BookingNotConfirmed"), Text("UxOk"));
            else if (attachReceipt)
                await AttachReceiptAsync(saved.Id, version, ct);
            if (ct.IsCancellationRequested || version != sessionService.ContextVersion || sessionService.CurrentTripId != mutation.ExpectedTripId) return;
            if (_fromBookings)
            {
                await Shell.Current.GoToAsync("..");
                return;
            }
        }
        if (editing is null && (_recommendation is not null || _requestedGap is not null) && result.Item is { } item)
        {
            _closed = true;
            await Shell.Current.Navigation.PopToRootAsync(animated: false);
            if (sessionService.ContextVersion == version && sessionService.CurrentTripId == mutation.ExpectedTripId
                && sessionService.CanEditItinerary && !sessionService.MustChangePassword)
                await Shell.Current.GoToAsync("//main/schedule", new ShellNavigationQueryParameters { ["InitialDate"] = item.Date });
            return;
        }
        if (ReturnToDayReview && Shell.Current.Navigation.NavigationStack.Reverse().Skip(1).FirstOrDefault() is DayConflictPage)
        {
            await Shell.Current.GoToAsync("..");
            return;
        }
        await Shell.Current.Navigation.PopToRootAsync(animated: false);
        await Shell.Current.GoToAsync("//main/schedule");

        void RequireEditAccess()
        {
            if (!sessionService.CanEditItinerary || sessionService.MustChangePassword)
                throw new InvalidOperationException(LocalizationResourceManager.Instance["ItemEditingUnavailable"]);
        }

        async Task<ItineraryItemMutationResponse?> SaveMutationAsync(ItineraryItemMutationRequest request)
        {
            // Permission can expire during draft persistence or overlap confirmation.
            RequireEditAccess();
            if (editing is { } id) return await apiClient.UpdateItineraryItemAsync(token, id, request, ct);
            if (IsPlaceSheet && (!PlaceSessionCurrent || !ValidateSlot(request))) return null;
            if (IsPlaceSheet) RememberAttempt(request);
            var response = await apiClient.CreateItineraryItemAsync(token, request, ct, notifyChanged: false);
            if (IsPlaceSheet && response is not null) RememberAttempt(null);
            return response;
        }
    });

    private async Task AttachReceiptAsync(Guid id, long version, CancellationToken ct)
    {
        bool Current() => !ct.IsCancellationRequested && sessionService.ContextVersion == version
            && sessionService.CanEditItinerary && !sessionService.MustChangePassword;
        try
        {
            if (attachments is null || documentLinks is null) throw new InvalidOperationException();
            if (await documentLinks.GetAsync(id, ct) is not null && Current()
                && !await Shell.Current.DisplayAlertAsync(Text("BookingDocument"), Text("BookingReplace"),
                    Text("CommonSave"), Text("CommonCancel"))) return;
            if (!Current()) return;
            var file = await attachments.PickAndAttachAsync(LocalDocumentCategory.Reservations, null, Text("BookingDocument"), ct);
            if (file is not null && Current())
                await documentLinks.SetAsync(new(id, file.Id, null, file.Title), ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            // The booking has already been acknowledged. Never repeat the itinerary write for a file error.
            if (Current()) await Shell.Current.DisplayAlertAsync(Text("BookingTitle"), Text("BookingReceiptFailed"), Text("UxOk"));
        }
    }

    [RelayCommand]
    private async Task CancelAsync()
    {
        if (_closed) return;
        if (IsPlaceSheet)
        {
            StopSheet();
            if (DismissSheet is not null) DismissSheet();
            else await Shell.Current.GoToAsync("..");
            return;
        }
        CancelLoading();
        CancelPlaceSearch();
        if (_fromBookings)
        {
            await Shell.Current.GoToAsync("..");
            return;
        }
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
        _segments = setup?.Segments ?? [];
        if (IsPlaceSheet) _sheetSchedule = setup?.Schedule;
        if (setup?.ArrivalDate is { } arrivalDate)
        {
            MinimumDate = arrivalDate.ToDateTime(TimeOnly.MinValue);
            var last = setup.DepartureDate ?? arrivalDate;
            if (sessionService.IsFreeMapPreview && !FreePlanningPolicy.CanPlanDate(arrivalDate, last))
                last = arrivalDate.AddDays(FreePlanningPolicy.MaximumDays - 1);
            MaximumDate = last.ToDateTime(TimeOnly.MinValue);
        }
        RefreshCurrentCity();
        if (CanSearchPlaces && string.IsNullOrWhiteSpace(_selectedGooglePlaceId)
            && !_selectedLatitude.HasValue && NormalizeSearchText(LocationName).Length >= 2)
            await SearchPlaceSuggestionsAsync();
        return setup;
    }

    private void RefreshCurrentCity()
    {
        var date = DateOnly.FromDateTime(Date);
        _transferRoute = TripCityScope.TransferRoute(_segments, date);
        CurrentCity = TripCityScope.ForDate(_segments, date).FirstOrDefault() ?? _fallbackCity;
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
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(EditorTitle));
        OnPropertyChanged(nameof(IsNewItem)); OnPropertyChanged(nameof(IsExistingItem));
        OnPropertyChanged(nameof(SaveButtonText));
        OnPropertyChanged(nameof(CanSearchPlaces));
        OnPropertyChanged(nameof(ShowTitleInput));
    }

    private static string NormalizeSearchText(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool TextContains(string value, string query) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(
            value, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}
