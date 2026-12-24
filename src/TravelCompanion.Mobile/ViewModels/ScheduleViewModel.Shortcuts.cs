using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class ScheduleViewModel
{
    public bool ShowAssistant => TripExtras.For(_sessionService).Assistant && _sessionService.CanUseAssistant;
    private (bool Focus, bool Tomorrow, bool PlanNow)? _shortcutVisibility;

    private bool IsOverviewCurrent => _sessionService.HasSession
        && _overviewUserId == _sessionService.CurrentUserId
        && _overviewSchedule is { } schedule && schedule.TripId == _sessionService.CurrentTripId;

    // Pass activation replaces the token and clears all Free content. Only carry the
    // date into the new session, never the old day's data or its access decision.
    private (long Context, Guid Trip, DateOnly Date)? _passDay;
    internal DateOnly? SelectedDateForPass => IsOverviewCurrent && _sessionService.IsFreeMapPreview
        && _selectedDate >= _tripStartsOn && _selectedDate <= _tripEndsOn ? _selectedDate : null;
    internal bool HasPendingPassDay => _passDay is { } day && day.Context == _sessionService.ContextVersion
        && day.Trip == _sessionService.CurrentTripId;

    internal bool RememberPassDay(long context, DateOnly date)
    {
        if (context != _sessionService.ContextVersion || !_sessionService.HasSession
            || _sessionService.IsFreeMapPreview || !_sessionService.HasKnownValidAccess
            || _sessionService.CurrentTripId is not { } trip) return false;
        _passDay = (context, trip, date);
        return true;
    }

    internal DateOnly? TakePassDay(TripScheduleDto schedule)
    {
        var date = HasPendingPassDay && _passDay is { } day && day.Trip == schedule.TripId
            && day.Date >= schedule.StartsOn && day.Date <= schedule.EndsOn ? day.Date : (DateOnly?)null;
        _passDay = null;
        return date;
    }

    public bool HasDailyOverview => HasFocusItem || HasTomorrowOverview;
    public bool HasFocusItem => IsOverviewCurrent && _selectedDate == TripToday && _dayContext.Activity is not null;

    public bool HasTomorrowOverview => IsOverviewCurrent && _selectedDate == TripToday
        && _dayContext.Tomorrow.HasValue && TripExtras.For(_sessionService).Tomorrow;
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
        && _tripStartsOn <= TripToday && _tripEndsOn >= TripToday
        && TripExtras.For(_sessionService).PlanNow && ShowAssistant;
    [RelayCommand] private async Task OpenTomorrowAsync()
    {
        RefreshUpcomingActivity();
        if (!HasTomorrowOverview || _overviewSchedule is not { } schedule || _dayContext.Tomorrow is not { } date) return;
        await Shell.Current.Navigation.PushModalAsync(new TomorrowOverviewPage(schedule, date, TripDayOverview.HotelBase(schedule, date, _hotelsByDate)));
    }
    [RelayCommand] private async Task FreeTimeAsync()
    {
        if (!HasFreeTimeShortcut) return;
        await Shell.Current.GoToAsync("assistant", new ShellNavigationQueryParameters { ["FreeTimeDate"] = TripToday });
    }

    public void RefreshShortcuts()
    {
        OnPropertyChanged(nameof(ShowAssistant));
        var current = (HasFocusItem, HasTomorrowOverview, HasFreeTimeShortcut);
        if (_shortcutVisibility == current) return;
        _shortcutVisibility = current;
        OnPropertyChanged(nameof(HasDailyOverview));
        OnPropertyChanged(nameof(HasTomorrowOverview));
        OnPropertyChanged(nameof(HasFreeTimeShortcut));
    }
}
