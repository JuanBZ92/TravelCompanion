using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class ScheduleViewModel : ViewModelBase, ISessionStateResettable
{
    private const string AllCitiesKey = "All Cities";
    private readonly AuthSessionService _sessionService;
    private readonly MobileBootstrapStore _bootstrapStore;
    private readonly MobileTodayStore _todayStore;
    private readonly TravelCompanionApiClient _apiClient;
    private readonly ILocationService _locationService;
    private readonly SessionLogoutService _sessionLogoutService;
    private readonly BuilderTripStore _builderTripStore;
    private readonly OfflineSyncCoordinator _syncCoordinator;
    private readonly MobileSyncStateStore _syncStateStore;
    private readonly ProductAnalyticsTracker _analytics;
    private readonly OfflineTripPreparationService _offlinePreparation;
    private readonly TripDocumentStore _documents;
    private readonly ReservationDocumentLinkStore _documentLinks;
    private readonly PendingItineraryActionStore _pendingActions;
    public string ReviewTripText => LocalizationResourceManager.Instance["ReviewTrip"];
    [RelayCommand] private Task ReviewTripAsync() => Shell.Current.GoToAsync(nameof(TripReviewPage));
    [RelayCommand] private Task PrepareTripAsync() => Shell.Current.GoToAsync(nameof(TripPreparationPage));
    public Task SelectInitialDateAsync(DateOnly date) => SelectDayAsync(DayFilters.FirstOrDefault(item => item.Date == date));

    private readonly ILogger<ScheduleViewModel> _logger;
    private readonly List<ScheduleItemDto> _allItems = [];
    private TripScheduleDto? _overviewSchedule;
    private Guid? _overviewUserId;
    private TripDayContext _dayContext = TripDayContext.Empty;
    private readonly List<RecommendationDto> _recommendations = [];
    private readonly Dictionary<string, ScheduleTypeSectionViewModel> _sectionCache = new(StringComparer.Ordinal);
    private ReservationType _selectedType = ReservationType.Event;
    private string _tripTitle = "Your Trip";
    private string? _tripDates;
    private DateOnly? _tripStartsOn;
    private DateOnly? _tripEndsOn;
    private Guid? _tripId;
    private int? _builderRevision;
    private DateOnly? _selectedDate;
    private bool _improveDayNavigating;
    private string _selectedCity = "Tu viaje";
    private string? _previewMessage;
    private string? _stayTitle;
    private ScheduleItemDto? _selectedItem;
    private ScheduleItemDto? _focusItem;
    private ReservationDocumentLink? _focusDocument;
    private TodayDto? _today;
    private ScheduleTypeSectionViewModel? _activeSection;
    private IReadOnlyList<ScheduleDayViewModel> _activeDays = [];
    private IReadOnlyList<ScheduleTimelineItemViewModel> _selectedTimelineItems = [];
    private IReadOnlyList<ScheduleTodaySectionViewModel> _todaySections = [];
    private IReadOnlyList<ScheduleTodayLoadingSectionViewModel> _todayLoadingSections = [];
    private bool _isTodayLoading;
    private CancellationTokenSource? _selectedDayLoadCancellation;
    private GeoPointDto? _currentLocation;
    private bool _hasRequestedLocation;
    private readonly HashSet<Guid> _nearbyVisitPrompts = [];
    private bool _routeOpening;
    private readonly Dictionary<DateOnly, string> _citiesByDate = [];
    private readonly Dictionary<DateOnly, TodayHotelBaseDto> _hotelsByDate = [];
    private readonly Dictionary<DateOnly, TodayDto> _todayByDate = [];
    private readonly Dictionary<DateOnly, DayReviewDto> _dayReviewsByDate = [];
    private readonly HashSet<DateOnly> _trackedDayReviews = [];
    private TodayHotelBaseDto? _selectedHotelBase;
    private DayReviewViewModel? _selectedDayReview;
    private string _destinationName = "Tu viaje";
    private string _tripTimeZoneId = "Asia/Tokyo";
    private DateOnly? _lastTripToday;

    [RelayCommand]
    private async Task CalculateRouteAsync(TodayReservationViewModel? reservation)
    {
        if (reservation is not null) await OpenRoutePlannerAsync(reservation.Item);
    }

    public bool CanPlanFocusRoute => HasFocusItem && _sessionService.CanCalculateRoutes && _sessionService.HasKnownValidAccess;

    [RelayCommand]
    private async Task OpenFocusRouteAsync()
    {
        RefreshUpcomingActivity();
        if (CanPlanFocusRoute && _focusItem is { } item) await OpenRoutePlannerAsync(item);
    }

    private async Task OpenRoutePlannerAsync(ScheduleItemDto item, string mode = "WALK", bool fromCurrent = false)
    {
        if (_routeOpening || !_sessionService.CanCalculateRoutes || !_sessionService.HasKnownValidAccess || !item.HasExactTime) return;
        _routeOpening = true;
        try
        {
            var version = _sessionService.ContextVersion; var trip = _tripId; var date = _selectedDate;
            var hotel = _selectedHotelBase;
            if (hotel is null && _overviewSchedule is { } schedule && TripDayOverview.Hotel(schedule, item.Date) is { } stay)
                hotel = new(string.IsNullOrWhiteSpace(stay.LocationName) ? stay.Title : stay.LocationName,
                    stay.Address, stay.ProviderPlaceId, stay.Latitude, stay.Longitude);
            await Shell.Current.Navigation.PushModalAsync(new RoutePlannerPage(item, hotel, _allItems.ToArray(), _tripTimeZoneId,
                _sessionService, _apiClient, _locationService,
                () => version == _sessionService.ContextVersion && trip == _tripId && date == _selectedDate, mode, fromCurrent));
        }
        finally { _routeOpening = false; }
    }

    public ObservableCollection<ScheduleTypeSectionViewModel> TypeSections { get; } = [];
    public ObservableCollection<ScheduleTypeFilterViewModel> TypeFilters { get; } = [];
    public ObservableCollection<CityFilterViewModel> CityFilters { get; } = [];
    public ObservableCollection<ScheduleDayFilterViewModel> DayFilters { get; } = [];
    public ScheduleDayFilterViewModel? SelectedDayFilter => ScheduleDayNavigation.Find(DayFilters, _selectedDate);
    public ScheduleDayFilterViewModel? PreviousDayFilter => ScheduleDayNavigation.Find(DayFilters, _selectedDate, -1);
    public ScheduleDayFilterViewModel? NextDayFilter => ScheduleDayNavigation.Find(DayFilters, _selectedDate, 1);
    public bool HasDaySelector => SelectedDayFilter is not null;
    public bool HasPreviousDay => PreviousDayFilter is not null;
    public bool HasNextDay => NextDayFilter is not null;
    public string DaySelectorLabel => SelectedDayFilter?.SelectedLabel(StayTitle) ?? string.Empty;
    public string DaySelectorDescription => SelectedDayFilter?.SelectedDescription(StayTitle) ?? string.Empty;
    public bool IsDaySelectorReadOnly => !CanOpenStayMap;
    public string DaySelectorMapDescription => string.Format(LocalizationResourceManager.Instance.CurrentCulture,
        LocalizationResourceManager.Instance["UXAuditOpenStayForDate"], SelectedDayFilter?.FullDateLabel, StayTitle);
    public string PreviousDayDescription => string.Format(LocalizationResourceManager.Instance.CurrentCulture,
        LocalizationResourceManager.Instance["UXAuditPreviousDay"], PreviousDayFilter?.FullDateLabel);
    public string NextDayDescription => string.Format(LocalizationResourceManager.Instance.CurrentCulture,
        LocalizationResourceManager.Instance["UXAuditNextDay"], NextDayFilter?.FullDateLabel);
    public Task MoveSelectedDayAsync(int offset) => offset is -1 or 1
        ? SelectDayAsync(ScheduleDayNavigation.Find(DayFilters, _selectedDate, offset))
        : Task.CompletedTask;
    public IReadOnlyList<ScheduleDayViewModel> ActiveDays
    {
        get => _activeDays;
        private set => SetProperty(ref _activeDays, value);
    }

    public IReadOnlyList<ScheduleTimelineItemViewModel> SelectedTimelineItems
    {
        get => _selectedTimelineItems;
        private set => SetProperty(ref _selectedTimelineItems, value);
    }

    public IReadOnlyList<ScheduleTodaySectionViewModel> TodaySections
    {
        get => _todaySections;
        private set => SetProperty(ref _todaySections, value);
    }

    public IReadOnlyList<ScheduleTodayLoadingSectionViewModel> TodayLoadingSections
    {
        get => _todayLoadingSections;
        private set => SetProperty(ref _todayLoadingSections, value);
    }

    public DayReviewViewModel? SelectedDayReview
    {
        get => _selectedDayReview;
        private set
        {
            if (SetProperty(ref _selectedDayReview, value))
            {
                OnPropertyChanged(nameof(ShowDayReview));
            }
        }
    }

    public bool ShowDayReview => !ShowTodayLoading && SelectedDayReview?.HasIssues == true
        && !IsDayConfirmed;
    private bool IsDayConfirmed => _sessionService.CurrentUserId is { } user && _tripId is { } trip && _selectedDate is { } date
        && Preferences.Default.Get(DayReviewConfirmation.Key(user, trip, date), "") == DayReviewConfirmation.Fingerprint(_allItems, date);
    public void RefreshDayConfirmation() => OnPropertyChanged(nameof(ShowDayReview));
    public bool ShowImproveDay => _selectedDate.HasValue && _tripId.HasValue
        && _sessionService.ExperienceMode != ExperienceMode.CuratedPremium;
    public bool ShowAdaptDay => ShowImproveDay && _selectedDate is { } date
        && _allItems.Any(item => item.Date == date && item.CanAdapt);
    public bool IsSelectedDayLocked => _sessionService.IsFreeMapPreview
        && _tripStartsOn is { } start && _selectedDate is { } date
        && !FreePlanningPolicy.CanPlanDate(start, date);
    public bool CanEditSelectedDay => _sessionService.CanEditItinerary && !IsSelectedDayLocked;
    public string LockedDayMessage => LocalizationResourceManager.Instance["FreePlanningLockedDay"];
    public string UnlockTripLabel => LocalizationResourceManager.Instance["FreePlanningUnlockTrip"];
    public string ImproveDayLabel => IsSelectedDayLocked ? UnlockTripLabel : LocalizationResourceManager.Instance["TodayImproveDay"];
    public string ImproveDaySubtitle => LocalizationResourceManager.Instance["TodayImproveSubtitle"];
    public bool HasFreshVisibleData => _bootstrapStore.HasFreshSnapshot()
        && (!_selectedDate.HasValue || _todayStore.HasFreshSnapshot(_selectedDate.Value));

    public bool HasScheduleItems => _allItems.Count > 0;
    public bool HasItineraryActions => _tripId.HasValue;
    public bool CanManageItinerary => _sessionService.IsBuilder
        && CanEditSelectedDay
        && !_sessionService.RequiresTripSetup
        && _tripStartsOn.HasValue;
    public void RefreshAccessState()
    {
        if (_offlineStatus.Length > 0 && !CanShowOfflineStatus) OfflineStatus = string.Empty;
        var active = ActiveCatalogGrants();
        if (TodaySections.Any(section => section.Locations.Any(location => !CatalogAccess.Allows(active, location.Recommendation))))
            RebuildSelectedDay();
        OnPropertyChanged(nameof(CanManageItinerary));
        var today = TripToday;
        if (_lastTripToday is { } previous && previous != today)
        {
            _lastTripToday = today;
            if (_selectedDate == previous && _tripStartsOn <= today && _tripEndsOn >= today)
            {
                _selectedDate = today;
                _today = _todayByDate.GetValueOrDefault(today);
                RebuildSelectedDay();
            }
            NotifyFocusChanged();
            OnPropertyChanged(nameof(ShowFinishedToday));
            OnPropertyChanged(nameof(DayEyebrow));
        }
        RefreshUpcomingActivity();
    }

    [RelayCommand]
    private Task RedeemPassAsync() => PaywallNavigation.OpenAsync(TravelCompanion.Shared.Dtos.PaywallEntryPoint.Today);

    public bool HasSelectedDayItems => TodaySections.Any(section => section.HasContent);
    private bool IsOverviewCurrent => _sessionService.HasSession
        && _overviewUserId == _sessionService.CurrentUserId
        && _overviewSchedule is { } schedule && schedule.TripId == _sessionService.CurrentTripId;
    public bool HasDailyOverview => IsOverviewCurrent && _selectedDate == TripToday && _dayContext.HasContent;
    public bool HasFocusItem => HasDailyOverview && _dayContext.Activity is not null;
    public bool ShowFinishedToday => IsOverviewCurrent && _selectedDate == TripToday && !HasFocusItem && !ShowTodayLoading;
    public string TodayStatus => LocalizationResourceManager.Instance[TripDayOverview.TodayMessage(_allItems, TripToday,
        _today?.Sections.Any(x => x.Recommendations.Count > 0) == true)];
    public bool HasTomorrowOverview => HasDailyOverview && _dayContext.Tomorrow.HasValue;
    public string TomorrowSummary => _overviewSchedule is { } schedule && _dayContext.Tomorrow is { } date
        ? TripDayOverview.FirstPlan(schedule, date)?.Title ?? "" : "";
    public string TomorrowDate => _dayContext.Tomorrow is { } date
        ? date.ToString("dddd d MMMM", LocalizationResourceManager.Instance.CurrentCulture) : "";
    public string TomorrowPlanCount
    {
        get
        {
            if (_overviewSchedule is not { } schedule || _dayContext.Tomorrow is not { } date) return "";
            var count = TripDayOverview.DayPlans(schedule, date).Count;
            return count == 1 ? LocalizationResourceManager.Instance["TomorrowPreviewSingle"]
                : string.Format(LocalizationResourceManager.Instance["TomorrowPreviewCount"], count);
        }
    }
    public string TomorrowDescription => $"{LocalizationResourceManager.Instance["TomorrowTitle"]}. {TomorrowDate}. {TomorrowSummary}. {TomorrowPlanCount}";
    public bool HasFreeTimeShortcut => IsOverviewCurrent && _selectedDate == TripToday
        && _tripStartsOn <= TripToday && _tripEndsOn >= TripToday;
    [RelayCommand] private async Task OpenTomorrowAsync()
    {
        RefreshUpcomingActivity();
        if (!HasTomorrowOverview || _overviewSchedule is not { } schedule || _dayContext.Tomorrow is not { } date) return;
        await Shell.Current.Navigation.PushModalAsync(new TomorrowOverviewPage(schedule, date, _hotelsByDate.GetValueOrDefault(date)));
    }
    [RelayCommand] private async Task FreeTimeAsync()
    {
        if (!HasFreeTimeShortcut) return;
        if (!_sessionService.CanUseAssistant) { await PaywallNavigation.OpenAsync(PaywallEntryPoint.Assistant); return; }
        await Shell.Current.GoToAsync("//main/assistant", new ShellNavigationQueryParameters { ["FreeTimeDate"] = TripToday });
    }
    private DateOnly TripToday => DateOnly.FromDateTime(UpcomingActivitySelector.GetTripNow(_tripTimeZoneId, DateTimeOffset.UtcNow));
    public string FocusPlace => _focusItem is null ? string.Empty
        : string.Equals(_focusItem.LocationName, _focusItem.Title, StringComparison.OrdinalIgnoreCase)
            ? !string.IsNullOrWhiteSpace(_focusItem.Address) ? _focusItem.Address : _focusItem.City
            : !string.IsNullOrWhiteSpace(_focusItem.LocationName) ? _focusItem.LocationName : _focusItem.Address;
    public bool CanOpenFocusMap => HasFocusItem && _focusItem is not null && (!string.IsNullOrWhiteSpace(_focusItem.Address) || !string.IsNullOrWhiteSpace(_focusItem.LocationName));
    public bool HasFocusDocument => HasFocusItem && _focusDocument is not null;
    public bool ShowInitialLoading => IsBusy && DayFilters.Count == 0;
    public bool ShowTodayLoading => _isTodayLoading && _selectedDate.HasValue;
    public bool ShowTodayContent => !ShowTodayLoading;
    public bool ShowEmptyState => HasLoaded
        && !IsBusy
        && !HasSelectedDayItems
        && !HasStayCard
        && !_tripStartsOn.HasValue;
    public bool HasPreviewMessage => !string.IsNullOrWhiteSpace(PreviewMessage);
    public bool HasStayCard => !string.IsNullOrWhiteSpace(StayTitle);
    public bool CanOpenStayMap => _selectedHotelBase is not null;

    [RelayCommand]
    private async Task OpenStayMapAsync()
    {
        if (!CanOpenStayMap || _selectedHotelBase is not { } hotel) return;
        await GoogleMapsLauncher.OpenAsync($"{hotel.Name}, {hotel.Address}", hotel.ProviderPlaceId);
    }
    public string SelectedCity => _selectedCity;
    public string SelectedDateLabel => _selectedDate.HasValue
        ? FormatLongDate(_selectedDate.Value)
        : TripDates ?? string.Empty;
    public string DayEyebrow => _selectedDate == TripToday ? "HOY · YUKU JAPAN" : "ITINERARIO · YUKU JAPAN";
    public string AmbientGlyph => GetAmbientGlyph(SelectedCity);
    public string? PreviewMessage
    {
        get => _previewMessage;
        private set => SetProperty(ref _previewMessage, value);
    }

    public string? StayTitle
    {
        get => _stayTitle;
        private set => SetProperty(ref _stayTitle, value);
    }

    public string SelectedTypeLabel => _selectedType switch
    {
        ReservationType.Flight => "Vuelos",
        ReservationType.Lodging => "Hospedajes",
        _ => "Eventos"
    };
    public string FocusTitle => _focusItem?.Title ?? "Tu viaje";
    public string FocusSubtitle => _focusItem is null
        ? "Cuando haya reservas, vas a ver aca el proximo momento relevante."
        : $"{_focusItem.TypeLabel} en {NormalizeCity(_focusItem.City)}";
    public string FocusMeta => _focusItem is null ? string.Empty
        : $"{(_dayContext.IsInProgress ? LocalizationResourceManager.Instance["DayActivityInProgress"] + " · " : "")}{_focusItem.StartsAt:HH\\:mm} · {LocalizationResourceManager.Instance[FocusTypeKey]}";
    private string FocusTypeKey => _focusItem?.Type switch
    {
        ReservationType.Flight => "UXAuditDocumentFlight",
        ReservationType.Lodging => "DayActivityCheckIn",
        _ => _focusItem?.PlanningKind switch
        {
            ScheduleItemKind.Recommendation => "DayActivityPlan",
            ScheduleItemKind.ConfirmedReservation => "DayActivityReservation",
            _ => "DayActivityEvent"
        }
    };

    [RelayCommand]
    private async Task OpenFocusDetailAsync()
    {
        RefreshUpcomingActivity();
        if (!HasFocusItem || _focusItem is not { } item) return;
        var contextVersion = _sessionService.ContextVersion;
        await _analytics.TrackAsync("next_activity_opened", "today", tripId: _tripId);
        RefreshUpcomingActivity();
        if (!HasFocusItem || contextVersion != _sessionService.ContextVersion || _focusItem != item) return;
        await OpenScheduleItemAsync(item);
    }

    [RelayCommand]
    private async Task OpenFocusMapAsync()
    {
        RefreshUpcomingActivity();
        if (!CanOpenFocusMap || _focusItem is not { } item) return;
        var contextVersion = _sessionService.ContextVersion;
        await _analytics.TrackAsync("next_activity_opened", "route", tripId: _tripId);
        RefreshUpcomingActivity();
        if (!HasFocusItem || contextVersion != _sessionService.ContextVersion || _focusItem != item) return;
        await GoogleMapsLauncher.OpenAsync($"{item.LocationName}, {item.Address}", item.ProviderPlaceId);
    }

    [RelayCommand]
    private async Task OpenFocusDocumentAsync()
    {
        RefreshUpcomingActivity();
        if (!HasFocusDocument || _focusDocument is not { } document) return;
        var contextVersion = _sessionService.ContextVersion;
        try
        {
            await _documents.OpenLinkedAsync(document);
            if (!IsOverviewCurrent || contextVersion != _sessionService.ContextVersion) return;
            await _analytics.TrackAsync("next_activity_opened", "document", tripId: _tripId);
        }
        catch
        {
            if (!IsOverviewCurrent || contextVersion != _sessionService.ContextVersion) return;
            await Shell.Current.DisplayAlertAsync(LocalizationResourceManager.Instance["LinkedDocumentUnavailableTitle"],
                LocalizationResourceManager.Instance["LinkedDocumentUnavailable"], "OK");
        }
    }

    public async Task RefreshFocusDocumentAsync()
    {
        var item = _focusItem;
        var version = _sessionService.ContextVersion;
        ReservationDocumentLink? link = null;
        try
        {
            if (item is not null)
            {
                link = await _documentLinks.GetAsync(item.Id);
                if (link?.LocalDocumentId is { } id && !await _documents.ExistsAsync(id))
                {
                    await _documentLinks.RemoveDocumentAsync(id);
                    link = null;
                }
            }
        }
        catch { link = null; }
        if (version != _sessionService.ContextVersion || _focusItem?.Id != item?.Id) return;
        _focusDocument = link;
        OnPropertyChanged(nameof(HasFocusDocument));
    }

    public ScheduleViewModel(
        AuthSessionService sessionService,
        MobileBootstrapStore bootstrapStore,
        MobileTodayStore todayStore,
        TravelCompanionApiClient apiClient,
        ILocationService locationService,
        SessionLogoutService sessionLogoutService,
        BuilderTripStore builderTripStore,
        OfflineSyncCoordinator syncCoordinator,
        MobileSyncStateStore syncStateStore,
        ProductAnalyticsTracker analytics,
        OfflineTripPreparationService offlinePreparation,
        TripDocumentStore documents,
        ReservationDocumentLinkStore documentLinks,
        PendingItineraryActionStore pendingActions,
        ILogger<ScheduleViewModel> logger)
    {
        _sessionService = sessionService;
        _bootstrapStore = bootstrapStore;
        _todayStore = todayStore;
        _apiClient = apiClient;
        _locationService = locationService;
        _sessionLogoutService = sessionLogoutService;
        _builderTripStore = builderTripStore;
        _syncCoordinator = syncCoordinator;
        _syncStateStore = syncStateStore;
        _analytics = analytics;
        _offlinePreparation = offlinePreparation;
        _documents = documents;
        _documentLinks = documentLinks;
        _pendingActions = pendingActions;
        _logger = logger;
        _bootstrapStore.ScheduleUpdated += OnScheduleCacheUpdated;
    }

    public string TripTitle
    {
        get => _tripTitle;
        set => SetProperty(ref _tripTitle, value);
    }

    public string? TripDates
    {
        get => _tripDates;
        set => SetProperty(ref _tripDates, value);
    }

    public ScheduleItemDto? SelectedItem
    {
        get => _selectedItem;
        set => SetProperty(ref _selectedItem, value);
    }

    public void ResetForNewSession()
    {
        CancelSelectedDayLoading();
        _citiesByDate.Clear();
        _hotelsByDate.Clear();
        _todayByDate.Clear();
        _dayReviewsByDate.Clear();
        _trackedDayReviews.Clear();
        ResetLoadState();
        _allItems.Clear();
        _recommendations.Clear();
        _sectionCache.Clear();
        ActiveDays = [];
        SelectedTimelineItems = [];
        TodaySections = [];
        TodayLoadingSections = [];
        SetTodayLoading(false);
        TypeSections.Clear();
        _activeSection = null;
        TypeFilters.Clear();
        CityFilters.Clear();
        DayFilters.Clear();
        _selectedType = ReservationType.Event;
        _tripStartsOn = null;
        _tripEndsOn = null;
        _tripId = null;
        OfflineStatus = string.Empty;
        _overviewSchedule = null;
        _overviewUserId = null;
        _dayContext = TripDayContext.Empty;
        _builderRevision = null;
        _selectedDate = null;
        _selectedCity = "Tu viaje";
        PreviewMessage = null;
        StayTitle = null;
        _focusItem = null;
        _focusDocument = null;
        _tripTimeZoneId = "Asia/Tokyo";
        _lastTripToday = null;
        _today = null;
        _selectedHotelBase = null;
        SelectedDayReview = null;
        _destinationName = "Tu viaje";
        _currentLocation = null;
        _hasRequestedLocation = false;
        _nearbyVisitPrompts.Clear();
        TripTitle = "Your Trip";
        TripDates = null;
        SelectedItem = null;
        NotifySelectedDayChanged();
        NotifyFocusChanged();
        OnPropertyChanged(nameof(HasFocusDocument));
        OnPropertyChanged(nameof(CanManageItinerary));
        OnPropertyChanged(nameof(HasItineraryActions));
    }

    [RelayCommand]
    private Task LoadScheduleAsync()
    {
        return LoadAsync(async ct =>
        {
            var token = await _sessionService.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token))
            {
                _sessionService.Clear();
                await Shell.Current.GoToAsync("//login");
                return;
            }

            await LoadScheduleLocalFirstAsync(token, forceRefresh: false, ct);
            await RefreshBuilderSetupVersionAsync(token, ct);
        });
    }

    [RelayCommand]
    private Task RefreshScheduleAsync()
    {
        return LoadAsync(async ct =>
        {
            var token = await _sessionService.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token))
            {
                _sessionService.Clear();
                await Shell.Current.GoToAsync("//login");
                return;
            }

            await _syncCoordinator.SynchronizeVersionsAsync(token, force: true, ct);
            await LoadScheduleLocalFirstAsync(token, forceRefresh: false, ct);
            await RefreshBuilderSetupVersionAsync(token, ct);
            await UpdateOfflineStatusAsync();
        });
    }

    [RelayCommand]
    private async Task OpenScheduleItemAsync(ScheduleItemDto? item)
    {
        if (item is null)
        {
            return;
        }

        SelectedItem = null;
        await Shell.Current.GoToAsync(
            nameof(ScheduleItemDetailPage),
            new Dictionary<string, object>
            {
                ["ScheduleItem"] = item
            });
    }

    [RelayCommand]
    private void ToggleTypeFilter(ReservationType type)
    {
        var stopwatch = Stopwatch.StartNew();
        _selectedType = type;
        OnPropertyChanged(nameof(SelectedTypeLabel));
        foreach (var filter in TypeFilters)
        {
            filter.IsSelected = filter.Type == type;
        }

        UpdateCityFilters();
        ApplyCityFilter();
        stopwatch.Stop();

        _logger.LogInformation(
            "Schedule type filter changed in {ElapsedMs}ms. Type={ReservationType}; VisibleDays={VisibleDays}; VisibleItems={VisibleItems}.",
            stopwatch.Elapsed.TotalMilliseconds,
            type,
            ActiveDays.Count,
            ActiveDays.Sum(day => day.Count));
    }

    [RelayCommand]
    private void ToggleCityFilter(string? cityName)
    {
        if (string.IsNullOrWhiteSpace(cityName))
        {
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var filter = CityFilters.FirstOrDefault(f => f.CityName == cityName);
        if (filter is null)
        {
            return;
        }

        // If clicking "All Cities"
        if (filter.IsAllCities)
        {
            // Deselect all other cities and select "All Cities"
            foreach (var f in CityFilters)
            {
                f.IsSelected = f.IsAllCities;
            }
        }
        else
        {
            // Toggle the clicked city
            filter.IsSelected = !filter.IsSelected;

            // If at least one specific city is selected, deselect "All Cities"
            var allCitiesFilter = CityFilters.FirstOrDefault(f => f.IsAllCities);
            if (allCitiesFilter is not null)
            {
                var anySelected = CityFilters.Any(f => !f.IsAllCities && f.IsSelected);
                allCitiesFilter.IsSelected = !anySelected;
            }
        }

        ApplyCityFilter();
        stopwatch.Stop();

        _logger.LogInformation(
            "Schedule city filter changed in {ElapsedMs}ms. City={CityName}; Type={ReservationType}; VisibleDays={VisibleDays}; VisibleItems={VisibleItems}.",
            stopwatch.Elapsed.TotalMilliseconds,
            cityName,
            _selectedType,
            ActiveDays.Count,
            ActiveDays.Sum(day => day.Count));
    }

    [RelayCommand]
    private void ClearFilters()
    {
        foreach (var filter in CityFilters)
        {
            filter.IsSelected = filter.IsAllCities;
        }

        ApplyCityFilter();
    }

    [RelayCommand]
    private async Task AddPersonalItemAsync(ScheduleTodaySectionViewModel? section)
    {
        if (section is null) return;
        if (!CanEditSelectedDay) { await RedeemPassAsync(); return; }
        if (_sessionService.RequiresTripSetup)
        {
            await BuilderSetupNavigation.OpenAsync();
            return;
        }
        await Shell.Current.GoToAsync(nameof(ItineraryItemEditorPage), new Dictionary<string, object>
        {
            ["Date"] = section.Date,
            ["PeriodKey"] = section.PeriodKey
        });
    }

    [RelayCommand]
    private Task EditItineraryAsync()
    {
        return CanManageItinerary
            ? BuilderSetupNavigation.OpenAsync()
            : Task.CompletedTask;
    }

    [RelayCommand]
    private async Task ShareItineraryAsync()
    {
        if (!_tripStartsOn.HasValue || !_tripEndsOn.HasValue || _allItems.Count == 0)
        {
            return;
        }

        var text = ItineraryShareFormatter.Format(
            _destinationName,
            _tripStartsOn.Value,
            _tripEndsOn.Value,
            _allItems);
        await Share.Default.RequestAsync(new ShareTextRequest
        {
            Title = $"Mi viaje a {_destinationName}",
            Text = text
        });
    }

    [RelayCommand]
    private async Task DeleteItineraryAsync()
    {
        if (!CanManageItinerary || IsBusy)
        {
            return;
        }

        await LoadAsync(async ct =>
        {
            var token = await _sessionService.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token))
            {
                ErrorMessage = "Tu sesión venció. Vuelve a ingresar con tu PIN.";
                return;
            }

            var tripId = _tripId;
            if (!tripId.HasValue)
            {
                ErrorMessage = "El itinerario ya no existe o fue reemplazado en otro dispositivo. Actualiza Today antes de continuar.";
                return;
            }

            var contextVersion = _sessionService.ContextVersion;
            var result = await BuilderTripDeletionFlow.ExecuteAsync(
                tripId.Value,
                cancellationToken => _apiClient.GetBuilderTripSetupAsync(token, cancellationToken),
                async setup =>
                {
                    if (contextVersion != _sessionService.ContextVersion) return false;
                    _builderRevision = setup.Revision;
                    return await Shell.Current.DisplayAlertAsync(
                        LocalizationResourceManager.Instance["DeleteTripTitle"],
                        LocalizationResourceManager.Instance["DeleteTripWithDocuments"],
                        LocalizationResourceManager.Instance["DeleteTripTitle"],
                        "Cancelar") && contextVersion == _sessionService.ContextVersion;
                },
                async (request, cancellationToken) =>
                    await _apiClient.DeleteBuilderTripSetupAsync(token, request, cancellationToken),
                ct);
            if (result == BuilderTripDeletionResult.Unavailable)
            {
                ErrorMessage = LocalizationResourceManager.Instance["ItineraryDeleteRefreshFailed"];
                return;
            }
            if (result == BuilderTripDeletionResult.TripChanged)
            {
                ErrorMessage = "El itinerario ya no existe o fue reemplazado en otro dispositivo. Actualiza Today antes de continuar.";
                return;
            }
            if (result != BuilderTripDeletionResult.Deleted || contextVersion != _sessionService.ContextVersion) return;
            await _builderTripStore.ClearAsync();
            var userId = _sessionService.CurrentUserId;
            if (userId.HasValue) { await _documents.DeleteTripAsync(userId.Value, tripId.Value); await MauiProgram.Services.GetRequiredService<JournalStore>().DeleteTripAsync(userId.Value, tripId.Value); }
            if (userId.HasValue) await MauiProgram.Services.GetRequiredService<ExpenseStore>().DeleteTripAsync(userId.Value, tripId.Value);
            if (userId.HasValue) await MauiProgram.Services.GetRequiredService<DayPlannerStore>().DeleteTripAsync(userId.Value, tripId.Value);
            if (contextVersion != _sessionService.ContextVersion) return;
            _sessionService.MarkTripDeleted();
            await _sessionLogoutService.ResetContentAsync(userId);
            if (Shell.Current is AppShell shell)
            {
                shell.ApplySessionTabs(_sessionService);
            }

            await Shell.Current.GoToAsync(AppShell.GetAuthenticatedLandingRoute(_sessionService));
        });
    }

    [RelayCommand]
    private Task EditPersonalItemAsync(TodayReservationViewModel? reservation)
    {
        if (reservation is null || !reservation.Item.IsTravelerOwned) return Task.CompletedTask;
        return Shell.Current.GoToAsync(nameof(ItineraryItemEditorPage), new Dictionary<string, object> { ["ScheduleItem"] = reservation.Item });
    }

    [RelayCommand]
    private Task ReviewSelectedDayAsync() => _selectedDate is { } date
        ? Shell.Current.GoToAsync(nameof(DayConflictPage), new ShellNavigationQueryParameters { ["ReviewDate"] = date })
        : Task.CompletedTask;

    [RelayCommand]
    private async Task ImproveDayAsync()
    {
        if (!ShowImproveDay || _improveDayNavigating) return;
        _improveDayNavigating = true;
        try
        {
            if (!CanEditSelectedDay) { await RedeemPassAsync(); return; }
            if (_selectedDate is not { } date) return;
            var parameters = new ShellNavigationQueryParameters
            {
                ["Date"] = date, ["City"] = SelectedCity
            };
            await Shell.Current.GoToAsync(nameof(ImproveDayPage), parameters);
        }
        catch (Exception) { ErrorMessage = LocalizationResourceManager.Instance["PlanningTryAgain"]; }
        finally { _improveDayNavigating = false; }
    }

    [RelayCommand]
    private async Task DeletePersonalItemAsync(TodayReservationViewModel? reservation)
    {
        if (reservation is null || !reservation.Item.IsTravelerOwned) return;
        await DeleteTravelerItemAsync(reservation.Item);
    }

    [RelayCommand]
    private async Task RemovePersonalRecommendationAsync(TodayLocationViewModel? location)
    {
        if (location?.AssignedItem is not { IsTravelerOwned: true } item) return;
        await DeleteTravelerItemAsync(item);
    }

    private async Task DeleteTravelerItemAsync(ScheduleItemDto item)
    {
        var version = _sessionService.ContextVersion;
        if (!CanEditSelectedDay) { await RedeemPassAsync(); return; }
        var confirmed = await Shell.Current.DisplayAlertAsync("Quitar plan", $"¿Quitar {item.Title} del itinerario?", "Quitar", "Cancelar");
        if (!confirmed) return;
        var token = await _sessionService.GetTokenAsync();
        if (string.IsNullOrWhiteSpace(token)) return;
        var revision = _builderRevision;
        if (!revision.HasValue)
        {
            var setup = await _builderTripStore.GetAsync(token);
            revision = setup?.Revision;
        }
        if (!revision.HasValue || version != _sessionService.ContextVersion) return;
        var result = await _apiClient.DeleteItineraryItemAsync(token, item.Id, revision.Value);
        if (version != _sessionService.ContextVersion) return;
        if (result?.Success != true)
        {
            ErrorMessage = result?.Message ?? "No se pudo eliminar el plan.";
            return;
        }
        _builderRevision = result.Revision;
        try { await _documentLinks.RemoveReservationAsync(item.Id); }
        catch (Exception exception) { _logger.LogWarning(exception, "Could not clear document link for deleted reservation {ReservationId}", item.Id); }
        await _bootstrapStore.ApplyConfirmedAsync(version, result.Revision, async () =>
        {
            await _todayStore.InvalidateAllAsync();
            return version == _sessionService.ContextVersion
                && await _bootstrapStore.RemoveScheduleItemAsync(item.Id, result.Revision);
        });
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SelectDayAsync(ScheduleDayFilterViewModel? day)
    {
        day = ScheduleDayNavigation.ResolveChoice(DayFilters, day);
        if (day is null || _selectedDate == day.Date || !_sessionService.HasSession)
        {
            return;
        }

        CancelSelectedDayLoading();
        var loadCancellation = new CancellationTokenSource();
        _selectedDayLoadCancellation = loadCancellation;
        var contextVersion = _sessionService.ContextVersion;
        var tripId = _tripId;
        var stopwatch = Stopwatch.StartNew();
        _selectedDate = day.Date;
        _today = _todayByDate.GetValueOrDefault(day.Date);
        SetTodayLoading(_today is null);
        RebuildSelectedDay();
        stopwatch.Stop();

        _logger.LogInformation(
            "Schedule day changed in {ElapsedMs}ms. Date={Date}; VisibleItems={VisibleItems}.",
            stopwatch.Elapsed.TotalMilliseconds,
            day.Date,
            SelectedTimelineItems.Count);

        try
        {
            var token = await _sessionService.GetTokenAsync();
            if (!string.IsNullOrWhiteSpace(token) && !loadCancellation.IsCancellationRequested
                && contextVersion == _sessionService.ContextVersion && tripId == _tripId
                && _selectedDate == day.Date)
            {
                await LoadTodayForSelectedDateAsync(token, forceRefresh: false, loadCancellation.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when another date is selected or the page is closed.
        }
        finally
        {
            if (ReferenceEquals(_selectedDayLoadCancellation, loadCancellation))
            {
                _selectedDayLoadCancellation = null;
                if (contextVersion == _sessionService.ContextVersion && tripId == _tripId
                    && _selectedDate == day.Date && ShowTodayLoading)
                    CompleteTodayLoadingWithScheduleFallback();
            }
            loadCancellation.Dispose();
        }
    }

    public new void CancelLoading()
    {
        base.CancelLoading();
        CancelSelectedDayLoading();
    }

    private void CancelSelectedDayLoading()
    {
        _selectedDayLoadCancellation?.Cancel();
        _selectedDayLoadCancellation = null;
    }

    private async Task LoadScheduleLocalFirstAsync(
        string token,
        bool forceRefresh,
        CancellationToken cancellationToken = default)
    {
#if ANDROID || IOS
        using var measurement = MobileOperationMeasurement.Start("schedule_load_measured");
#endif
        var usableContentStopwatch = Stopwatch.StartNew();
        var usableContentLogged = false;
        if (forceRefresh)
        {
            _hasRequestedLocation = false;
        }

        var cached = await _bootstrapStore.GetCachedAsync(cancellationToken: cancellationToken);
        var canShowCached = cached is not null;
        if (canShowCached)
        {
            ApplyBootstrapSchedule(cached!.Value);
            HasLoaded = true;
            _logger.LogInformation(
                "Schedule usable content available in {ElapsedMs}ms. Source=cache; ForceRefresh={ForceRefresh}.",
                usableContentStopwatch.Elapsed.TotalMilliseconds,
                forceRefresh);
            usableContentLogged = true;
            MarkLastUpdated(cached.SavedAt);
            StatusMessage = forceRefresh
                ? "Actualizando itinerario..."
                : null;
        }

        // Hydrate the visible day before any network request, even when its TTL expired.
        if (canShowCached && _selectedDate is { } cachedDate)
        {
            var cachedToday = await _todayStore.GetCachedAsync(cachedDate, cancellationToken);
            if (_selectedDate == cachedDate)
            {
                if (cachedToday is not null) ApplyToday(cachedToday.Value);
                else CompleteTodayLoadingWithScheduleFallback();
            }
        }

        var shouldRefreshBootstrap = forceRefresh || !_bootstrapStore.HasFreshSnapshot();
        var bootstrapRefreshed = false;
        if (shouldRefreshBootstrap)
        {
            var result = await _bootstrapStore.RefreshResultAsync(token, cancellationToken: cancellationToken);
            if (result.IsUnauthorized)
            {
                _sessionService.Clear();
                await Shell.Current.GoToAsync("//login");
                return;
            }

            if (result.Value is { } bootstrap)
            {
                ApplyBootstrapSchedule(bootstrap);
                if (!usableContentLogged)
                {
                    _logger.LogInformation(
                        "Schedule usable content available in {ElapsedMs}ms. Source=network; ForceRefresh={ForceRefresh}.",
                        usableContentStopwatch.Elapsed.TotalMilliseconds,
                        forceRefresh);
                    usableContentLogged = true;
                }
                MarkLastUpdated(DateTimeOffset.UtcNow);
                bootstrapRefreshed = true;
                StatusMessage = null;
            }
            else if (cached is null)
            {
                throw new HttpRequestException("No pudimos cargar el itinerario. Comprueba la conexión e inténtalo de nuevo.");
            }
            else
            {
                ApplyBootstrapSchedule(cached.Value);
                MarkLastUpdated(cached.SavedAt);
                StatusMessage = null;
            }
        }

        _currentLocation ??= await _locationService.GetLastKnownLocationAsync(cancellationToken);
        await LoadTodayForSelectedDateAsync(
            token,
            forceRefresh: forceRefresh || bootstrapRefreshed,
            cancellationToken);
        _ = UpdateLocationAfterContentAsync(cancellationToken);
    }

    private async Task RefreshBuilderSetupVersionAsync(string token, CancellationToken cancellationToken)
    {
        if (!_sessionService.IsBuilder || !_tripId.HasValue)
        {
            _builderRevision = null;
            return;
        }

        var version = _sessionService.ContextVersion;
        try
        {
            var setup = await _builderTripStore.GetAsync(token, cancellationToken: cancellationToken);
            if (version == _sessionService.ContextVersion && setup is not null && setup.TripId == _tripId)
            {
                _builderRevision = Math.Max(_builderRevision ?? 0, setup.Revision);
                ApplyBuilderDayMetadata(setup);
            }
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            // The loaded schedule still carries a usable revision offline.
        }
    }

    private async Task LoadTodayForSelectedDateAsync(
        string token,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        if (!_selectedDate.HasValue)
        {
            return;
        }

        var selectedDate = _selectedDate.Value;
        var contextVersion = _sessionService.ContextVersion;
        var tripId = _tripId;
        bool IsCurrentSelection() => !cancellationToken.IsCancellationRequested
            && contextVersion == _sessionService.ContextVersion && tripId == _tripId && _selectedDate == selectedDate;
        var cached = await _todayStore.GetCachedAsync(selectedDate, cancellationToken);
        if (!IsCurrentSelection()) return;
        var canShowCached = cached is not null;
        if (canShowCached && _selectedDate == selectedDate)
        {
            ApplyToday(cached!.Value);
        }
        else if (_selectedDate == selectedDate)
        {
            CompleteTodayLoadingWithScheduleFallback();
        }

        if (!forceRefresh && _todayStore.HasFreshSnapshot(selectedDate))
        {
            if (_selectedDate == selectedDate)
            {
                await PromptForNearbyVisitAsync(token, cancellationToken);
            }
            return;
        }

        try
        {
            var result = await _todayStore.RefreshResultAsync(
                token,
                selectedDate,
                null,
                cancellationToken);
            if (!IsCurrentSelection()) return;
            if (result.IsUnauthorized)
            {
                _sessionService.Clear();
                await Shell.Current.GoToAsync("//login");
                return;
            }

            if (result.Value is { } today && _selectedDate == selectedDate)
            {
                ApplyToday(today);
                await PromptForNearbyVisitAsync(token, cancellationToken);
            }
            else if (cached is null && _selectedDate == selectedDate)
            {
                CompleteTodayLoadingWithScheduleFallback();
            }
            else if (!canShowCached && cached is not null && _selectedDate == selectedDate)
            {
                ApplyToday(cached.Value);
                StatusMessage = null;
            }
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            if (!IsCurrentSelection())
            {
                return;
            }

            if (cached is not null)
            {
                if (!canShowCached)
                {
                    ApplyToday(cached.Value);
                    StatusMessage = null;
                }
            }
            else
            {
                StatusMessage = LocalizationResourceManager.Instance["AssistantOfflineStatusNoCache"];
                CompleteTodayLoadingWithScheduleFallback();
            }
        }
    }

    private void ApplyToday(TodayDto today, bool includeHotelMetadata = true)
    {
        _todayByDate[today.Date] = today;
        if (!string.IsNullOrWhiteSpace(today.City))
        {
            _citiesByDate[today.Date] = today.City;
            DayFilters.FirstOrDefault(item => item.Date == today.Date)?.UpdateCity(today.City);
        }
        if (includeHotelMetadata && today.HotelBase is not null)
        {
            _hotelsByDate[today.Date] = today.HotelBase;
        }
        if (_selectedDate != today.Date)
        {
            return;
        }

        _today = today;
        SetTodayLoading(false);
        RebuildSelectedDay();
    }

    private void ApplyBuilderDayMetadata(BuilderTripSetupDto setup)
    {
        _citiesByDate.Clear();
        _hotelsByDate.Clear();
        foreach (var segment in setup.Segments)
        {
            for (var date = segment.StartsOn; date <= segment.EndsOn; date = date.AddDays(1))
            {
                _citiesByDate[date] = segment.City;
                if (!string.IsNullOrWhiteSpace(segment.HotelName) || !string.IsNullOrWhiteSpace(segment.HotelPlaceId))
                {
                    _hotelsByDate[date] = new TodayHotelBaseDto(
                        string.IsNullOrWhiteSpace(segment.HotelName) ? "Hotel" : segment.HotelName,
                        segment.HotelAddress ?? string.Empty,
                        segment.HotelPlaceId,
                        segment.HotelLatitude,
                        segment.HotelLongitude)
                    {
                        Attribution = string.IsNullOrWhiteSpace(segment.HotelPlaceId) ? null : "Google Maps"
                    };
                }
            }
        }

        foreach (var day in DayFilters)
        {
            if (_citiesByDate.TryGetValue(day.Date, out var city))
            {
                day.UpdateCity(city);
            }
        }
        RebuildSelectedDay();
    }

    private void CompleteTodayLoadingWithScheduleFallback()
    {
        SetTodayLoading(false);
        RebuildSelectedDay();
    }

    private void ApplyBootstrapSchedule(MobileBootstrapDto bootstrap)
    {
        _recommendations.Clear();
        _recommendations.AddRange(bootstrap.Recommendations ?? []);

        if (bootstrap.Schedule is null)
        {
            ApplyEmptySchedule();
            return;
        }

        ApplySchedule(bootstrap.Schedule);
    }

    private void ApplySchedule(TripScheduleDto schedule)
    {
        _overviewSchedule = schedule;
        _overviewUserId = _sessionService.CurrentUserId;
        var stopwatch = Stopwatch.StartNew();
        var sourceItems = schedule.Items ?? [];
        var previouslySelectedDate = _tripId == schedule.TripId
            ? _selectedDate
            : null;
        if (_tripId != schedule.TripId) _todayByDate.Clear();
        TripTitle = $"{schedule.DestinationName} for {schedule.TravelerName}";
        TripDates = $"{schedule.StartsOn:MMM d} - {schedule.EndsOn:MMM d, yyyy}";
        _destinationName = schedule.DestinationName;
        _tripTimeZoneId = schedule.TimeZoneId;
        _lastTripToday = TripToday;
        _tripStartsOn = schedule.StartsOn;
        _tripEndsOn = schedule.EndsOn;
        if (_tripId != schedule.TripId) OfflineStatus = string.Empty;
        _tripId = schedule.TripId;
        if (_sessionService.IsBuilder)
        {
            _builderRevision = schedule.Revision;
        }
        OnPropertyChanged(nameof(CanManageItinerary));
        OnPropertyChanged(nameof(HasItineraryActions));
        _allItems.Clear();
        _allItems.AddRange(sourceItems);
        _dayReviewsByDate.Clear();
        var dayReviews = schedule.DayReviews ?? ScheduleReviewAnalyzer.Analyze(sourceItems, schedule.StartsOn, schedule.EndsOn);
        foreach (var review in dayReviews)
        {
            _dayReviewsByDate[review.Date] = review;
        }
        _focusItem = null;
        _selectedDate = previouslySelectedDate.HasValue
            && previouslySelectedDate.Value >= schedule.StartsOn
            && previouslySelectedDate.Value <= schedule.EndsOn
                ? previouslySelectedDate
                : GetInitialSelectedDate(schedule, _allItems);
        _today = _selectedDate.HasValue
            ? _todayByDate.GetValueOrDefault(_selectedDate.Value)
            : null;
        // The schedule already contains reservations; Today only enriches this content.
        SetTodayLoading(false);
        RefreshUpcomingActivity();
        NotifyFocusChanged();
        RebuildDayFilters(schedule);
        RebuildSelectedDay();
        stopwatch.Stop();

        _logger.LogInformation(
            "Schedule applied in {ElapsedMs}ms. SourceItems={SourceItems}; SelectedDate={SelectedDate}; VisibleItems={VisibleItems}.",
            stopwatch.Elapsed.TotalMilliseconds,
            sourceItems.Count,
            _selectedDate,
            SelectedTimelineItems.Count);
    }

    private void ApplyEmptySchedule()
    {
        _overviewSchedule = null;
        _overviewUserId = null;
        _dayContext = TripDayContext.Empty;
        TripTitle = "Your Trip";
        TripDates = "No reservations yet.";
        _allItems.Clear();
        _sectionCache.Clear();
        _focusItem = null;
        _focusDocument = null;
        ActiveDays = [];
        SelectedTimelineItems = [];
        TodaySections = [];
        TodayLoadingSections = [];
        SetTodayLoading(false);
        TypeSections.Clear();
        _activeSection = null;
        TypeFilters.Clear();
        UpdateTypeFilters();
        CityFilters.Clear();
        CityFilters.Add(new CityFilterViewModel(AllCitiesKey, isSelected: true));
        DayFilters.Clear();
        _tripStartsOn = null;
        _tripEndsOn = null;
        _tripId = null;
        OfflineStatus = string.Empty;
        _builderRevision = null;
        _destinationName = "Tu viaje";
        _tripTimeZoneId = "Asia/Tokyo";
        _lastTripToday = null;
        _today = null;
        _selectedHotelBase = null;
        _citiesByDate.Clear();
        _hotelsByDate.Clear();
        _todayByDate.Clear();
        _dayReviewsByDate.Clear();
        SelectedDayReview = null;
        OnPropertyChanged(nameof(CanManageItinerary));
        OnPropertyChanged(nameof(HasItineraryActions));
        _selectedDate = null;
        _selectedCity = "Tu viaje";
        PreviewMessage = null;
        StayTitle = null;
        NotifySelectedDayChanged();
        NotifyFocusChanged();
        OnPropertyChanged(nameof(HasFocusDocument));
        OnPropertyChanged(nameof(HasScheduleItems));
        OnPropertyChanged(nameof(HasSelectedDayItems));
        OnPropertyChanged(nameof(ShowInitialLoading));
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    private void RebuildDayFilters(TripScheduleDto schedule)
    {
        DayFilters.Clear();

        var totalDays = schedule.EndsOn.DayNumber - schedule.StartsOn.DayNumber;
        for (var offset = 0; offset <= totalDays; offset++)
        {
            var date = schedule.StartsOn.AddDays(offset);
            DayFilters.Add(new ScheduleDayFilterViewModel(
                date,
                offset + 1,
                GetCityForDate(date, schedule.DestinationName),
                _selectedDate == date,
                _sessionService.IsFreeMapPreview && !FreePlanningPolicy.CanPlanDate(schedule.StartsOn, date)));
        }
    }

    private void RebuildSelectedDay()
    {
        RefreshUpcomingActivity();
        foreach (var filter in DayFilters)
        {
            filter.IsSelected = filter.Date == _selectedDate;
        }

        if (_selectedDate is null)
        {
            _selectedCity = "Tu viaje";
            _selectedHotelBase = null;
            StayTitle = null;
            OnPropertyChanged(nameof(CanOpenStayMap));
            PreviewMessage = null;
            SelectedTimelineItems = [];
            TodaySections = [];
            TodayLoadingSections = [];
            ActiveDays = [];
            SelectedDayReview = null;
            NotifySelectedDayChanged();
            return;
        }

        var selectedDate = _selectedDate.Value;
        var hasTimedReservation = ScheduleReviewAnalyzer.HasTimedReservation(selectedDate, _allItems);
        SelectedDayReview = _dayReviewsByDate.TryGetValue(selectedDate, out var review)
            && (hasTimedReservation || review.Issues.Any(issue => issue.Kind == DayReviewIssueKinds.PeriodOrderConflict))
            && review.Issues.Count > 0
            ? new DayReviewViewModel(review)
            : null;
        if (SelectedDayReview is not null && _trackedDayReviews.Add(selectedDate))
            _ = _analytics.TrackAsync("day_review_viewed", "today", tripId: _tripId);
        _selectedCity = GetCityForDate(selectedDate, _destinationName);
        _selectedHotelBase = _hotelsByDate.GetValueOrDefault(selectedDate);
        _selectedHotelBase ??= _today?.Date == selectedDate ? _today.HotelBase : null;
        StayTitle = _selectedHotelBase?.Name ?? GetStayTitleForDate(selectedDate);
        SelectedDayFilter?.UpdateStay(StayTitle, CanOpenStayMap);
        OnPropertyChanged(nameof(CanOpenStayMap));
        PreviewMessage = null;

        var selectedItems = _allItems
            .Where(item => item.Type != ReservationType.Lodging)
            .Where(item => item.Date == selectedDate)
            .OrderBy(item => item.StartsAt)
            .ToList();

        var dayNumber = _tripStartsOn.HasValue
            ? selectedDate.DayNumber - _tripStartsOn.Value.DayNumber + 1
            : 1;
        TodayLoadingSections = BuildTodayLoadingSections(dayNumber);
        TodaySections = _today is not null && _today.Date == selectedDate
            ? BuildTodaySections(_today, dayNumber)
            : ShowTodayLoading
                ? []
                : BuildTodaySections(selectedDate, dayNumber, selectedItems);
        SelectedTimelineItems = selectedItems
            .Select(item => new ScheduleTimelineItemViewModel(item, dayNumber))
            .ToList();
        ActiveDays = selectedItems.Count == 0
            ? []
            : [new ScheduleDayViewModel(selectedDate, selectedItems)];

        NotifySelectedDayChanged();
    }

    private UserEntitlementsDto? ActiveCatalogGrants() =>
        CatalogAccess.Active(_sessionService, _bootstrapStore.CurrentEntitlements, DateTimeOffset.UtcNow);

    [RelayCommand]
    private async Task OpenRecommendationAsync(RecommendationDto? recommendation)
    {
        if (recommendation is null || !CatalogAccess.Allows(ActiveCatalogGrants(), recommendation))
        {
            return;
        }

        await Shell.Current.GoToAsync(
            nameof(RecommendationDetailPage),
            new Dictionary<string, object>
            {
                ["Recommendation"] = recommendation,
                ["IsUnlocked"] = true
            });
    }

    [RelayCommand]
    private async Task MarkLocationVisitedAsync(TodayLocationViewModel? location)
    {
        if (location is null || !CatalogAccess.Allows(ActiveCatalogGrants(), location.Recommendation))
        {
            return;
        }

        var confirmed = await Shell.Current.DisplayAlertAsync(
            "Marcar visitado",
            $"Marcamos {location.Title} como visitado para bajarlo de prioridad?",
            "Si",
            "No");
        if (!confirmed)
        {
            return;
        }

        await RecordRecommendationSignalAsync(
            location,
            RecommendationSignal.VisitedConfirmed,
            "today_manual");
    }

    [RelayCommand]
    private async Task DismissLocationAsync(TodayLocationViewModel? location)
    {
        if (location is null)
        {
            return;
        }

        await RecordRecommendationSignalAsync(
            location,
            RecommendationSignal.Dismissed,
            "today_dismiss");
    }

    private async Task RecordRecommendationSignalAsync(
        TodayLocationViewModel location,
        RecommendationSignal signal,
        string source)
    {
        var token = await _sessionService.GetTokenAsync();
        if (string.IsNullOrWhiteSpace(token) || !CatalogAccess.Allows(ActiveCatalogGrants(), location.Recommendation))
        {
            return;
        }

        var response = await _apiClient.SendRecommendationSignalAsync(
            token,
            location.Recommendation.Id,
            new RecommendationSignalRequest(
                signal,
                source,
                _currentLocation?.Latitude,
                _currentLocation?.Longitude,
                location.DistanceKm.HasValue ? location.DistanceKm.Value * 1000 : null,
                signal == RecommendationSignal.VisitedConfirmed ? 0.85m : null,
                DateTimeOffset.UtcNow));

        if (response?.Accepted == true)
        {
            StatusMessage = response.Message;
            await LoadTodayForSelectedDateAsync(token, forceRefresh: true, cancellationToken: default);
        }
        else
        {
            StatusMessage = "No pude registrar la accion. Intenta de nuevo cuando vuelva la conexion.";
        }
    }

    private async Task PromptForNearbyVisitAsync(
        string token,
        CancellationToken cancellationToken)
    {
        if (_today is null || _currentLocation is null)
        {
            return;
        }

        var active = ActiveCatalogGrants();
        var nearby = _today.Sections
            .SelectMany(section => section.Recommendations)
            .Where(item => CatalogAccess.Allows(active, item.Recommendation))
            .Where(recommendation => !recommendation.IsVisited)
            .Where(recommendation => recommendation.DistanceKm is <= 0.1m)
            .OrderBy(recommendation => recommendation.DistanceKm)
            .FirstOrDefault(recommendation => _nearbyVisitPrompts.Add(recommendation.Recommendation.Id));
        if (nearby is null)
        {
            return;
        }

        var confirmed = await Shell.Current.DisplayAlertAsync(
            "Estas cerca",
            $"Parece que estas cerca de {nearby.Recommendation.Title}. Lo marcamos como visitado?",
            "Si",
            "No");
        if (!confirmed || !CatalogAccess.Allows(ActiveCatalogGrants(), nearby.Recommendation))
        {
            return;
        }

        await _apiClient.SendRecommendationSignalAsync(
            token,
            nearby.Recommendation.Id,
            new RecommendationSignalRequest(
                RecommendationSignal.VisitedConfirmed,
                "today_nearby_confirmation",
                _currentLocation.Latitude,
                _currentLocation.Longitude,
                nearby.DistanceKm.HasValue ? nearby.DistanceKm.Value * 1000 : null,
                0.9m,
                DateTimeOffset.UtcNow),
            cancellationToken);
        await LoadTodayForSelectedDateAsync(token, forceRefresh: true, cancellationToken);
    }

    private IReadOnlyList<ScheduleTodaySectionViewModel> BuildTodaySections(
        TodayDto today,
        int dayNumber)
    {
        var active = ActiveCatalogGrants();
        return today.Sections
            .Select(section => new ScheduleTodaySectionViewModel(
                dayNumber,
                today.Date,
                section.PeriodKey,
                section.Title,
                section.Recommendations.All(r => CatalogAccess.Allows(active, r.Recommendation)) ? section.Description : string.Empty,
                section.Recommendations
                    .Select(recommendation =>
                    {
                        var assigned = FindAssignedItem(today.Date, section.PeriodKey, recommendation.Recommendation.Id);
                        var place = ScheduleRecommendationFallback.Project(recommendation.Recommendation, assigned, active);
                        if (place is null) return null;
                        var distance = CalculateDistanceKm(_currentLocation, place);
                        return ReferenceEquals(place, recommendation.Recommendation)
                            ? new TodayLocationViewModel(recommendation, assigned, distance)
                            : new TodayLocationViewModel(place, distance, true, assigned);
                    })
                    .OfType<TodayLocationViewModel>()
                    .ToList(),
                section.Reservations
                    .OrderBy(reservation => reservation.StartsAt)
                    .Select(reservation => new TodayReservationViewModel(
                        reservation,
                        _hotelsByDate.GetValueOrDefault(today.Date),
                        _sessionService.CanCalculateRoutes && _sessionService.HasKnownValidAccess))
                    .ToList(),
                CanEditSelectedDay))
            .ToList();
    }

    private static IReadOnlyList<ScheduleTodayLoadingSectionViewModel> BuildTodayLoadingSections(int dayNumber) =>
        TodayPeriod.All
            .Select(period => new ScheduleTodayLoadingSectionViewModel(
                ScheduleTodaySectionViewModel.FormatDayTitle(dayNumber),
                ScheduleTodaySectionViewModel.ResolvePeriodLabel(PeriodKey(period.Label), period.Label)))
            .ToList();

    private IReadOnlyList<ScheduleTodaySectionViewModel> BuildTodaySections(
        DateOnly selectedDate,
        int dayNumber,
        IReadOnlyList<ScheduleItemDto> selectedReservations)
    {
        var active = ActiveCatalogGrants();
        return TodayPeriod.All
            .Select(period =>
            {
                var periodItems = selectedReservations
                    .Where(item => item.EffectivePeriodKey == PeriodKey(period.Label))
                    .OrderBy(item => item.StartsAt)
                    .ToList();
                var reservations = periodItems
                    .Where(item => item.UsesFullCard)
                    .Select(item => new TodayReservationViewModel(
                        item,
                        _hotelsByDate.GetValueOrDefault(selectedDate),
                        _sessionService.CanCalculateRoutes && _sessionService.HasKnownValidAccess))
                    .ToList();
                var assignedLocations = periodItems
                    .Where(item => !item.UsesFullCard && item.RecommendationId.HasValue)
                    .Select(item => new
                    {
                        Item = item,
                        Recommendation = ScheduleRecommendationFallback.Project(
                            _recommendations.FirstOrDefault(recommendation => recommendation.Id == item.RecommendationId), item, active)
                    })
                    .Where(entry => entry.Recommendation is not null)
                    .Select(entry => new TodayLocationViewModel(
                        entry.Recommendation!,
                        CalculateDistanceKm(_currentLocation, entry.Recommendation!),
                        isAssigned: true,
                        assignedItem: entry.Item))
                    .ToList();
                var locations = assignedLocations;
                var curatedDescription = periodItems
                    .Where(item => item.PlanningKind == ScheduleItemKind.Recommendation)
                    .Where(item => item.RecommendationId is null || _recommendations.Any(place =>
                        place.Id == item.RecommendationId && CatalogAccess.Allows(active, place)))
                    .Select(item => ExtractCuratedDescription(item.Notes))
                    .FirstOrDefault(description => !string.IsNullOrWhiteSpace(description));

                return new ScheduleTodaySectionViewModel(
                    dayNumber,
                    selectedDate,
                    PeriodKey(period.Label),
                    period.Label,
                    curatedDescription ?? string.Empty,
                    locations,
                    reservations,
                    CanEditSelectedDay);
            })
            .ToList();
    }

    private ScheduleItemDto? FindAssignedItem(
        DateOnly date,
        string periodKey,
        Guid recommendationId) =>
        ScheduleActivityLookup.FindAssignedItem(_allItems, date, periodKey, recommendationId);

    private static string PeriodKey(string label) => label switch
    {
        "Mañana" => "morning",
        "Medio dia" or "Medio día" => "midday",
        "Noche" => "night",
        _ => "afternoon"
    };

    private IReadOnlyList<RecommendationDto> SelectRecommendationsForPeriod(
        TodayPeriod period,
        DateOnly selectedDate,
        ISet<Guid> usedRecommendationIds,
        GeoPointDto? rankingLocation = null,
        int maxSuggestions = 2)
    {
        var selectedCity = GetCityForDate(selectedDate, string.Empty);
        var candidates = _recommendations
            .Where(recommendation => !usedRecommendationIds.Contains(recommendation.Id))
            .Select(recommendation => new
            {
                Recommendation = recommendation,
                Score = ScoreRecommendationForPeriod(recommendation, period, selectedCity)
            })
            .OrderByDescending(candidate => candidate.Score)
            .ThenBy(candidate => CalculateDistanceKm(rankingLocation, candidate.Recommendation) ?? decimal.MaxValue)
            .ThenBy(candidate => candidate.Recommendation.Title)
            .Take(Math.Clamp(maxSuggestions, 0, 3))
            .Select(candidate => candidate.Recommendation)
            .ToList();

        foreach (var recommendation in candidates)
        {
            usedRecommendationIds.Add(recommendation.Id);
        }

        return candidates;
    }

    private static int ScoreRecommendationForPeriod(
        RecommendationDto recommendation,
        TodayPeriod period,
        string selectedCity)
    {
        var text = string.Join(
            ' ',
            recommendation.Title,
            recommendation.Category,
            recommendation.Neighborhood,
            string.Join(' ', recommendation.Tags)).ToLowerInvariant();
        var score = period.Keywords.Count(keyword => text.Contains(keyword, StringComparison.OrdinalIgnoreCase)) * 4;

        if (!string.IsNullOrWhiteSpace(selectedCity)
            && text.Contains(selectedCity.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase))
        {
            score += 2;
        }

        if (recommendation.SuggestedDurationMinutes is > 0 and <= 120)
        {
            score += 1;
        }

        if (recommendation.Rating >= 4)
        {
            score += 1;
        }

        return score;
    }

    private static string ExtractCuratedDescription(string notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return string.Empty;
        }

        const string prefix = "Descripcion:";
        var start = notes.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            return string.Empty;
        }

        start += prefix.Length;
        var end = notes.IndexOf(Environment.NewLine, start, StringComparison.Ordinal);
        return (end < 0 ? notes[start..] : notes[start..end]).Trim();
    }

    private async Task UpdateLocationAsync(CancellationToken cancellationToken)
    {
        if (_hasRequestedLocation)
        {
            return;
        }

        _hasRequestedLocation = true;
        _currentLocation = await _locationService.GetCurrentLocationAsync(cancellationToken);
        if (_currentLocation is not null)
        {
            RebuildSelectedDay();
        }
    }

    private async Task UpdateLocationAfterContentAsync(CancellationToken cancellationToken)
    {
        try
        {
            await UpdateLocationAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Expected when leaving the screen or starting another load.
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "Location refresh after rendering Today failed.");
        }
    }

    private static decimal? CalculateDistanceKm(GeoPointDto? currentLocation, RecommendationDto recommendation)
    {
        if (currentLocation is null)
        {
            return recommendation.DistanceKm;
        }

        if (recommendation.DestinationId == Guid.Empty
            && recommendation.Latitude == 0
            && recommendation.Longitude == 0)
        {
            return null;
        }

        const double earthRadiusKm = 6371;

        static double ToRadians(decimal degrees) => (double)degrees * Math.PI / 180;

        var latitudeDelta = ToRadians(recommendation.Latitude - currentLocation.Latitude);
        var longitudeDelta = ToRadians(recommendation.Longitude - currentLocation.Longitude);
        var originLatitudeRadians = ToRadians(currentLocation.Latitude);
        var targetLatitudeRadians = ToRadians(recommendation.Latitude);

        var a = Math.Sin(latitudeDelta / 2) * Math.Sin(latitudeDelta / 2)
            + Math.Cos(originLatitudeRadians) * Math.Cos(targetLatitudeRadians)
            * Math.Sin(longitudeDelta / 2) * Math.Sin(longitudeDelta / 2);

        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return Math.Round((decimal)(earthRadiusKm * c), 1);
    }

    private string GetCityForDate(DateOnly date, string fallback)
    {
        if (_citiesByDate.TryGetValue(date, out var configuredCity) && !string.IsNullOrWhiteSpace(configuredCity))
        {
            return configuredCity;
        }

        var sameDayCity = _allItems
            .Where(item => item.Date == date)
            .Select(item => NormalizeCity(item.City))
            .FirstOrDefault(city => !string.Equals(city, "Unknown City", StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(sameDayCity))
        {
            return sameDayCity;
        }

        var activeStayCity = _allItems
            .Where(item => item.Type == ReservationType.Lodging)
            .Where(item => item.Date <= date && (item.EndsOn is null || item.EndsOn >= date))
            .Select(item => NormalizeCity(item.City))
            .FirstOrDefault(city => !string.Equals(city, "Unknown City", StringComparison.OrdinalIgnoreCase));

        return string.IsNullOrWhiteSpace(activeStayCity)
            ? fallback
            : activeStayCity;
    }

    private string? GetStayTitleForDate(DateOnly date)
    {
        return _allItems
            .Where(item => item.Type == ReservationType.Lodging)
            .Where(item => item.Date <= date && (item.EndsOn is { } checkout ? checkout >= date : item.Date == date))
            .OrderByDescending(item => item.Date)
            .Select(item => string.IsNullOrWhiteSpace(item.LocationName) ? item.Title : item.LocationName)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
    }

    private void UpdateTypeFilters()
    {
        // Build filter list first to minimize CollectionChanged events
        var types = new[] { ReservationType.Event, ReservationType.Flight, ReservationType.Lodging };
        var newFilters = types.Select(type => new ScheduleTypeFilterViewModel(type, type == _selectedType)).ToList();

        TypeFilters.Clear();
        foreach (var filter in newFilters)
        {
            TypeFilters.Add(filter);
        }
    }

    private void UpdateCityFilters()
    {
        // Preserve current selections
        var currentSelections = CityFilters
            .Where(f => f.IsSelected)
            .Select(f => f.CityName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Build complete filter list first to minimize CollectionChanged events
        var newFilters = new List<CityFilterViewModel>();

        // Add "All Cities" filter
        var allCitiesSelected = currentSelections.Count == 0 ||
                               currentSelections.Contains(AllCitiesKey);
        newFilters.Add(new CityFilterViewModel(AllCitiesKey, isSelected: allCitiesSelected));

        // Add individual city filters
        var now = UpcomingActivitySelector.GetTripNow(_tripTimeZoneId, DateTimeOffset.UtcNow);
        var cities = _allItems
            .Where(item => item.Type == _selectedType)
            .Where(item => !IsPast(item, now))
            .Select(item => NormalizeCity(item.City))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase);

        foreach (var city in cities)
        {
            var isSelected = currentSelections.Contains(city);
            newFilters.Add(new CityFilterViewModel(city, isSelected: isSelected));
        }

        // If we had selections but none exist anymore, select "All Cities"
        if (currentSelections.Count > 0 &&
            !newFilters.Any(f => !f.IsAllCities && f.IsSelected))
        {
            var allCities = newFilters.FirstOrDefault(f => f.IsAllCities);
            if (allCities is not null)
            {
                allCities.IsSelected = true;
            }
        }

        // Clear and rebuild in one pass
        CityFilters.Clear();
        foreach (var filter in newFilters)
        {
            CityFilters.Add(filter);
        }
    }

    private void ApplyCityFilter()
    {
        var selectedCities = CityFilters
            .Where(f => !f.IsAllCities && f.IsSelected)
            .Select(f => f.CityName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // If no specific cities selected or "All Cities" is selected, show all
        var allCitiesSelected = CityFilters
            .FirstOrDefault(f => f.IsAllCities)?
            .IsSelected ?? true;

        ShowScheduleSection(_selectedType, selectedCities, allCitiesSelected);
    }

    private void ShowScheduleSection(
        ReservationType type,
        IReadOnlySet<string> selectedCities,
        bool allCitiesSelected)
    {
        var section = GetOrCreateScheduleSection(type, selectedCities, allCitiesSelected);
        foreach (var existingSection in TypeSections)
        {
            existingSection.IsVisible = ReferenceEquals(existingSection, section);
        }

        _activeSection = section;
        ActiveDays = section.Days;
        section.IsVisible = true;

        OnPropertyChanged(nameof(HasScheduleItems));
        OnPropertyChanged(nameof(ShowInitialLoading));
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    private ScheduleTypeSectionViewModel GetOrCreateScheduleSection(
        ReservationType type,
        IReadOnlySet<string> selectedCities,
        bool allCitiesSelected)
    {
        var cacheKey = GetSectionCacheKey(type, selectedCities, allCitiesSelected);
        if (_sectionCache.TryGetValue(cacheKey, out var section))
        {
            return section;
        }

        section = CreateScheduleSection(type, selectedCities, allCitiesSelected);
        _sectionCache[cacheKey] = section;
        TypeSections.Add(section);
        return section;
    }

    private ScheduleTypeSectionViewModel CreateScheduleSection(
        ReservationType type,
        IReadOnlySet<string> selectedCities,
        bool allCitiesSelected)
    {
        var now = UpcomingActivitySelector.GetTripNow(_tripTimeZoneId, DateTimeOffset.UtcNow);
        var filteredItems = _allItems
            .Where(item => item.Type == type)
            .Where(item => !IsPast(item, now));

        if (!allCitiesSelected && selectedCities.Count > 0)
        {
            filteredItems = filteredItems.Where(item => selectedCities.Contains(NormalizeCity(item.City)));
        }

        var dayGroups = filteredItems
            .GroupBy(item => item.Date)
            .OrderBy(group => group.Key)
            .Select(group => new ScheduleDayViewModel(
                group.Key,
                group.OrderBy(item => item.StartsAt)))
            .ToList();

        return new ScheduleTypeSectionViewModel(
            type,
            GetSectionCacheKey(type, selectedCities, allCitiesSelected),
            dayGroups);
    }

    private static string GetSectionCacheKey(
        ReservationType type,
        IReadOnlySet<string> selectedCities,
        bool allCitiesSelected)
    {
        if (allCitiesSelected || selectedCities.Count == 0)
        {
            return $"{type}|{AllCitiesKey}";
        }

        return $"{type}|{string.Join(";", selectedCities.Order(StringComparer.OrdinalIgnoreCase))}";
    }

    private static string NormalizeCity(string? city)
    {
        return string.IsNullOrWhiteSpace(city) ? "Unknown City" : city.Trim();
    }

    private static DateOnly? GetInitialSelectedDate(TripScheduleDto schedule, IReadOnlyList<ScheduleItemDto> items)
    {
        var today = DateOnly.FromDateTime(UpcomingActivitySelector.GetTripNow(schedule.TimeZoneId, DateTimeOffset.UtcNow));
        if (today >= schedule.StartsOn && today <= schedule.EndsOn)
        {
            return today;
        }

        var now = UpcomingActivitySelector.GetTripNow(schedule.TimeZoneId, DateTimeOffset.UtcNow);
        var nextItem = items
            .Where(item => !IsPast(item, now))
            .OrderBy(item => GetTimelineSortValue(item, now))
            .FirstOrDefault();

        return nextItem?.Date ?? schedule.StartsOn;
    }

    private void RefreshUpcomingActivity()
    {
        var context = TripDayOverview.ResolveContext(IsOverviewCurrent ? _overviewSchedule : null,
            _selectedDate, DateTimeOffset.UtcNow);
        var contextChanged = _dayContext != context;
        _dayContext = context;
        var next = context.Activity;
        if (_focusItem?.Id == next?.Id)
        {
            if (contextChanged) NotifyFocusChanged();
            return;
        }
        _focusItem = next;
        _focusDocument = null;
        NotifyFocusChanged();
        OnPropertyChanged(nameof(HasFocusDocument));
        _ = RefreshFocusDocumentAsync();
        OnPropertyChanged(nameof(ShowFinishedToday));
        OnPropertyChanged(nameof(CanOpenFocusMap));
        OnPropertyChanged(nameof(FocusPlace));
    }

    [RelayCommand]
    private async Task AdaptDayAsync()
    {
        if (!ShowAdaptDay || _selectedDate is null || IsBusy) return;
        var choice = await Shell.Current.DisplayActionSheetAsync("Adaptar mi día", "Cancelar", null,
            "Voy con retraso", "Quiero caminar menos", "Prefiero actividades interiores");
        var reason = choice switch
        {
            "Voy con retraso" => "late",
            "Quiero caminar menos" => "walk_less",
            "Prefiero actividades interiores" => "indoors",
            _ => null
        };
        if (reason is null) return;
        int? delay = null;
        if (reason == "late")
        {
            var answer = await Shell.Current.DisplayPromptAsync("¿Cuánto retraso llevás?",
                "Minutos (5 a 240)", "Continuar", "Cancelar", keyboard: Keyboard.Numeric, maxLength: 3);
            if (!int.TryParse(answer, out var minutes) || minutes is < 5 or > 240) return;
            delay = minutes;
        }
        if (_sessionService.IsFreeMapPreview || !_sessionService.CanEditItinerary)
        {
            _pendingActions.SetAdaptation(_selectedDate.Value, SelectedCity, reason, delay);
            await PaywallNavigation.OpenAsync(PaywallEntryPoint.Today);
            return;
        }
        await Shell.Current.GoToAsync("//main/assistant", new ShellNavigationQueryParameters
        {
            ["ReviewDate"] = _selectedDate.Value,
            ["ReviewCity"] = SelectedCity,
            ["AdaptationReason"] = reason,
            ["DelayMinutes"] = delay ?? 0
        });
    }

    private static bool IsPast(ScheduleItemDto item, DateTime now)
    {
        return GetEndDateTime(item) < now;
    }

    private static DateTime GetTimelineSortValue(ScheduleItemDto item, DateTime now)
    {
        var start = GetStartDateTime(item);
        var end = GetEndDateTime(item);
        if (start <= now && end >= now)
        {
            return now;
        }

        return start;
    }

    private static DateTime GetStartDateTime(ScheduleItemDto item)
    {
        return item.Date.ToDateTime(item.StartsAt);
    }

    private static DateTime GetEndDateTime(ScheduleItemDto item)
    {
        if (!item.HasExactTime) return item.Date.ToDateTime(TimeOnly.MaxValue);
        var endDate = item.EndsOn ?? item.Date;
        var endTime = item.EndsAt ?? item.StartsAt.AddMinutes(item.DurationMinutes ?? 60);
        return endDate.ToDateTime(endTime);
    }

    protected override void OnLoadStateChanged()
    {
        OnPropertyChanged(nameof(ShowInitialLoading));
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    private void SetTodayLoading(bool value)
    {
        if (_isTodayLoading == value)
        {
            return;
        }

        _isTodayLoading = value;
        OnPropertyChanged(nameof(ShowTodayLoading));
        OnPropertyChanged(nameof(ShowTodayContent));
        OnPropertyChanged(nameof(HasFocusItem));
        OnPropertyChanged(nameof(CanPlanFocusRoute));
        OnPropertyChanged(nameof(ShowFinishedToday));
        OnPropertyChanged(nameof(ShowDayReview));
    }

    private void OnScheduleCacheUpdated(object? sender, ScheduleCacheUpdatedEventArgs e)
    {
        _todayByDate.Clear();
        _today = null;
        ApplySchedule(e.Schedule);
        // Keep the newly saved item visible while Today is regenerated from the server.
        SetTodayLoading(false);
        RebuildSelectedDay();
        MarkLastUpdated(e.SavedAt);
        StatusMessage = null;
        _ = UpdateOfflineStatusAsync();
        _ = RefreshTodayAfterScheduleUpdateAsync();
    }

    private async Task RefreshTodayAfterScheduleUpdateAsync()
    {
        try
        {
            // Do not join a Today request that started before the itinerary mutation.
            // Its valid but older response would hide the last saved recommendation.
            await _todayStore.InvalidateAllAsync();
            var token = await _sessionService.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token) || !_selectedDate.HasValue)
            {
                return;
            }

            var selectedDate = _selectedDate.Value;
            var result = await _todayStore.RefreshResultAsync(
                token,
                selectedDate,
                null,
                CancellationToken.None);
            if (result.IsUnauthorized)
            {
                _sessionService.Clear();
                await Shell.Current.GoToAsync("//login");
                return;
            }

            if (result.Value is { } today && _selectedDate == selectedDate)
            {
                ApplyToday(today);
            }
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            _logger.LogWarning(
                "Today refresh after schedule update failed ({ErrorType}); keeping the updated schedule visible.",
                ex.GetType().Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Unexpected Today refresh failure after schedule update; keeping the updated schedule visible.");
        }
    }

    private void NotifyFocusChanged()
    {
        OnPropertyChanged(nameof(TodayStatus));
        OnPropertyChanged(nameof(HasDailyOverview));
        OnPropertyChanged(nameof(HasTomorrowOverview));
        OnPropertyChanged(nameof(TomorrowSummary));
        OnPropertyChanged(nameof(TomorrowDate));
        OnPropertyChanged(nameof(TomorrowPlanCount));
        OnPropertyChanged(nameof(TomorrowDescription));
        OnPropertyChanged(nameof(HasFreeTimeShortcut));
        OnPropertyChanged(nameof(HasFocusItem));
        OnPropertyChanged(nameof(CanPlanFocusRoute));
        OnPropertyChanged(nameof(ShowFinishedToday));
        OnPropertyChanged(nameof(FocusTitle));
        OnPropertyChanged(nameof(FocusSubtitle));
        OnPropertyChanged(nameof(FocusMeta));
    }

    private void NotifySelectedDayChanged()
    {
        OnPropertyChanged(nameof(SelectedDayFilter));
        OnPropertyChanged(nameof(PreviousDayFilter));
        OnPropertyChanged(nameof(NextDayFilter));
        OnPropertyChanged(nameof(HasDaySelector));
        OnPropertyChanged(nameof(HasPreviousDay));
        OnPropertyChanged(nameof(HasNextDay));
        OnPropertyChanged(nameof(DaySelectorLabel));
        OnPropertyChanged(nameof(DaySelectorDescription));
        OnPropertyChanged(nameof(DaySelectorMapDescription));
        OnPropertyChanged(nameof(IsDaySelectorReadOnly));
        OnPropertyChanged(nameof(PreviousDayDescription));
        OnPropertyChanged(nameof(NextDayDescription));
        OnPropertyChanged(nameof(DayEyebrow));
        OnPropertyChanged(nameof(HasFocusItem));
        OnPropertyChanged(nameof(ShowFinishedToday));
        OnPropertyChanged(nameof(SelectedCity));
        OnPropertyChanged(nameof(HasFreeTimeShortcut));
        OnPropertyChanged(nameof(SelectedDateLabel));
        OnPropertyChanged(nameof(ShowImproveDay));
        OnPropertyChanged(nameof(ShowAdaptDay));
        OnPropertyChanged(nameof(ImproveDayLabel));
        OnPropertyChanged(nameof(IsSelectedDayLocked));
        OnPropertyChanged(nameof(CanEditSelectedDay));
        OnPropertyChanged(nameof(CanManageItinerary));
        OnPropertyChanged(nameof(AmbientGlyph));
        OnPropertyChanged(nameof(HasPreviewMessage));
        OnPropertyChanged(nameof(HasStayCard));
        OnPropertyChanged(nameof(HasScheduleItems));
        OnPropertyChanged(nameof(HasSelectedDayItems));
        OnPropertyChanged(nameof(ShowInitialLoading));
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(ShowTodayLoading));
        OnPropertyChanged(nameof(ShowTodayContent));
    }

    private static string FormatLongDate(DateOnly date)
    {
        var culture = CultureInfo.CurrentCulture;
        var dayName = culture.TextInfo.ToTitleCase(date.ToString("dddd", culture));
        return $"{dayName} · {date.Day} de {date.ToString("MMMM", culture)}";
    }

    private static string GetAmbientGlyph(string city)
    {
        if (city.Contains("tok", StringComparison.OrdinalIgnoreCase))
        {
            return "東京";
        }

        if (city.Contains("kyo", StringComparison.OrdinalIgnoreCase)
            || city.Contains("kio", StringComparison.OrdinalIgnoreCase))
        {
            return "京都";
        }

        if (city.Contains("osaka", StringComparison.OrdinalIgnoreCase))
        {
            return "大阪";
        }

        if (city.Contains("hiroshima", StringComparison.OrdinalIgnoreCase))
        {
            return "広島";
        }

        return "旅";
    }
}
