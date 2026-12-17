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
    private DateOnly? _selectedDate;
    private TripScheduleDto? _overviewSchedule;
    public TodayDto? AppliedToday { get; private set; }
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
