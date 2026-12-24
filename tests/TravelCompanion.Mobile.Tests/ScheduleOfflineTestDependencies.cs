using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

// The actual offline command, local reads and bindable properties run without the native timeline.
public sealed partial class ScheduleViewModel(AuthSessionService sessions, OfflineTripPreparationService offline,
    MobileBootstrapStore bootstrap, MobileSyncStateStore sync) : ViewModelBase
{
    private readonly AuthSessionService _sessionService = sessions;
    private readonly OfflineTripPreparationService _offlinePreparation = offline;
    private readonly MobileBootstrapStore _bootstrapStore = bootstrap;
    private readonly MobileSyncStateStore _syncStateStore = sync;
    private readonly NullLogger<ScheduleViewModel> _logger = NullLogger<ScheduleViewModel>.Instance;
    private Guid? _tripId = sessions.CurrentTripId;
    private readonly Guid? _overviewUserId = sessions.CurrentUserId;
    private readonly MobileTodayStore _todayStore = new();
    private readonly ILocationService _locationService = new LocationService(NullLogger<LocationService>.Instance);
    private TodayHotelBaseDto? _selectedHotelBase;
    private readonly List<RecommendationDto> _recommendations = [];
    internal void AddPlaceForTest(RecommendationDto place) => _recommendations.Add(place);
    public ScheduleDayFilterViewModel? SelectedDayFilter { get; set; }
    public Guid? ActiveStopId { get; set; }
    public IReadOnlyList<DayStop> DayStops { get; private set; } = [];
    public void SetDirectionsForTest(DateOnly date, TodayHotelBaseDto? hotel, params DayStop[] stops)
    {
        SelectedDayFilter = new(date, 1, "Kyoto", isSelected: true);
        _selectedHotelBase = hotel;
        DayStops = stops;
    }
    private bool IsVisibleStop(ScheduleItemDto item) =>
        IsOverviewCurrent && DayStops.Any(s => ReferenceEquals(s.Item, item));
    private DateOnly? _selectedDate;
    private TripScheduleDto? _overviewSchedule;
    private readonly Dictionary<DateOnly, TodayHotelBaseDto?> _hotelsByDate = [];
    private readonly Dictionary<DateOnly, string> _citiesByDate = [];
    public void SetCityForTest(DateOnly date, string city) => _citiesByDate[date] = city;
    public Task SelectInitialDateAsync(DateOnly date)
    {
        _selectedDate = date;
        return Task.CompletedTask;
    }
    private TripDayContext _dayContext = TripDayContext.Empty;
    private DateOnly? _tripStartsOn, _tripEndsOn;
    private DateOnly TripToday { get; set; }
    public DateOnly? SelectedDateForTest => _selectedDate;
    public void SetOverviewForTest(TripScheduleDto schedule, DateOnly today, DateOnly selected)
    {
        _overviewSchedule = schedule;
        _tripStartsOn = schedule.StartsOn;
        _tripEndsOn = schedule.EndsOn;
        _selectedDate = selected;
        TripToday = today;
        RefreshUpcomingActivity();
        RefreshShortcuts();
    }
    private void RefreshUpcomingActivity() => _dayContext = TripDayOverview.ResolveContext(_overviewSchedule,
        _selectedDate, new DateTimeOffset(TripToday.ToDateTime(new TimeOnly(1, 0)), TimeSpan.Zero));
    public TodayDto? AppliedToday { get; private set; }
    internal MobileTodayStore DayStore => _todayStore;
    internal Task LoadSelectedDayAsync(CancellationToken ct = default) =>
        LoadTodayForSelectedDateAsync("synthetic", false, ct);
    private Task PromptForNearbyVisitAsync(string token, CancellationToken ct) => Task.CompletedTask;
    private void CompleteTodayLoadingWithScheduleFallback() => AppliedToday = null;
    private void ApplyToday(TodayDto today) => AppliedToday = today;
    public Task RefreshAfterEditAsync(TripScheduleDto schedule, Func<DateOnly, Task<ApiCallResult<TodayDto>>> refresh)
    {
        _overviewSchedule = schedule;
        _selectedDate = schedule.StartsOn;
        _todayStore.Refresh = refresh;
        return RefreshTodayAfterScheduleUpdateAsync();
    }
    private void ApplyBootstrapSchedule(MobileBootstrapDto bootstrap) => _tripId = bootstrap.Schedule?.TripId;
}
