using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class ScheduleViewModel
{
    private Guid? _activeStopId;
    private Guid? _shownAddition;
    private long _agendaMinute = -1;
    internal TripScheduleDto? NearbySchedule => IsOverviewCurrent ? _overviewSchedule : null;
    public Guid? ActiveStopId
    {
        get => _activeStopId;
        set
        {
            if (value is null || DayStops.Any(s => s.Item.Id == value))
                SetProperty(ref _activeStopId, value);
        }
    }

    public IReadOnlyList<DayStop> DayStops { get; private set; } = [];
    public IReadOnlyList<AgendaRow> Agenda { get; private set; } = [];
    public IReadOnlyList<AgendaRow> Timeline { get; private set; } = [];
    public IReadOnlyList<TodayLocationViewModel> DayIdeas { get; private set; } = [];
    public bool HasDayIdeas => DayIdeas.Count > 0;
    public string DayTitle => SelectedDayFilter is { } day
        ? string.Format(LocalizationResourceManager.Instance.CurrentCulture, LocalizationResourceManager.Instance["RevAgendaDate"],
            day.TripDayNumber, DayFilters.Count, day.City) : string.Empty;

    private void RefreshAgenda(bool force = false)
    {
        var instant = DateTimeOffset.UtcNow;
        var minute = instant.ToUnixTimeSeconds() / 60;
        if (!force && minute == _agendaMinute) return;
        _agendaMinute = minute;
        var today = TripToday;
        foreach (var filter in DayFilters) filter.IsToday = filter.Date == today;
        var rows = IsOverviewCurrent && _overviewSchedule is { } schedule && _selectedDate is { } date
            ? DayAgenda.Build(schedule, date, instant) : [];
        var added = CanEditSelectedDay ? RecentItineraryAddition.Find(_sessionService, _overviewSchedule) : null;
        if (added != null)
            rows = rows.Select(row => row.Item?.Id == added.ItemId ? row with { CanUndo = true } : row).ToArray();
        var timeline = DayAgenda.Timeline(rows, CanEditSelectedDay, UpcomingActivitySelector.GetTripNow(_tripTimeZoneId, instant));
        if (force || !Agenda.SequenceEqual(rows) || !Timeline.SequenceEqual(timeline))
        {
            Agenda = rows;
            Timeline = timeline;
            DayStops = rows.Select(r => r.Stop).OfType<DayStop>().ToArray();
            var highlighted = rows.FirstOrDefault(row => row.CanUndo)?.Item?.Id;
            ActiveStopId = highlighted.HasValue && _shownAddition != highlighted
                ? highlighted : DayMapMarker.Selected(DayStops, ActiveStopId)?.Item.Id;
            _shownAddition = highlighted;
            DayIdeas = IsOverviewCurrent
                ? TodaySections.SelectMany(s => s.Locations).Where(l => !l.IsAssigned && l.AssignedItem is null)
                    .DistinctBy(l => l.Recommendation.Id).ToList() : [];
            OnPropertyChanged(nameof(Agenda));
            OnPropertyChanged(nameof(Timeline));
            OnPropertyChanged(nameof(DayStops));
            OnPropertyChanged(nameof(DayTitle));
            OnPropertyChanged(nameof(DayIdeas));
            OnPropertyChanged(nameof(HasDayIdeas));
        }
    }

    [RelayCommand]
    private async Task UndoAdditionAsync(ScheduleItemDto? item, CancellationToken ct)
    {
        if (item == null || !IsVisibleStop(item) || !CanEditSelectedDay
            || RecentItineraryAddition.Find(_sessionService, _overviewSchedule) is not { } target
            || target.ItemId != item.Id) return;
        var version = _sessionService.ContextVersion;
        bool SameTrip() => version == _sessionService.ContextVersion && IsOverviewCurrent
            && _sessionService.CurrentTripId == target.TripId && _sessionService.HasKnownValidAccess;
        bool MayRemove() => SameTrip() && CanEditSelectedDay && _selectedDate == item.Date
            && _overviewSchedule?.Revision == target.Revision && IsVisibleStop(item);
        try
        {
            ErrorMessage = StatusMessage = null;
            var token = await _sessionService.GetTokenAsync();
            if (string.IsNullOrEmpty(token) || !MayRemove() || ct.IsCancellationRequested) return;
            var result = await target.UndoAsync(_sessionService, MayRemove,
                () => _apiClient.DeleteItineraryItemAsync(token, item.Id, target.Revision, ct, target.TripId),
                async () => (await _apiClient.GetBuilderTripSetupAsync(token, ct))?.Schedule, ct);
            if (!SameTrip() || result.Status == RecentItineraryAddition.Outcome.Cancelled) return;
            if (result.Status == RecentItineraryAddition.Outcome.Unconfirmed)
            {
                ErrorMessage = LocalizationResourceManager.Instance["RevUndoRetry"];
                return;
            }
            var removed = result.Status == RecentItineraryAddition.Outcome.Removed;
            await _bootstrapStore.ApplyConfirmedAsync(version, result.Revision, async () =>
            {
                await _todayStore.InvalidateAllAsync();
                if (!SameTrip()) return false;
                var applied = result.Schedule != null
                    ? await _bootstrapStore.ReplaceScheduleAsync(result.Schedule)
                    : await _bootstrapStore.RemoveScheduleItemAsync(item.Id, result.Revision);
                if (SameTrip()) await _builderTripStore.UpdateRevisionAsync(result.Revision);
                return applied && SameTrip();
            });
            if (!SameTrip()) return;
            if (_overviewSchedule is { } visible && visible.Revision < result.Revision)
            {
                if (result.Schedule != null) ApplySchedule(result.Schedule);
                else if (visible.Revision == target.Revision)
                    ApplySchedule(visible with
                    {
                        Revision = result.Revision, DayReviews = null,
                        Items = visible.Items.Where(i => i.Id != item.Id).ToArray()
                    });
            }
            if (removed)
            {
                try { await _documentLinks.RemoveReservationAsync(item.Id); }
                catch (Exception ex) { ClientDiagnostics.Record("undo_link_cleanup", exception: ex); }
                if (SameTrip()) await _apiClient.NotifyItineraryChangedAsync();
            }
            if (SameTrip() && !ct.IsCancellationRequested && _selectedDate == item.Date)
                StatusMessage = LocalizationResourceManager.Instance[removed ? "RevVisitRemoved" : "RevUndoChanged"];
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            ClientDiagnostics.Record("schedule_undo", exception: ex);
            if (SameTrip() && !ct.IsCancellationRequested)
                ErrorMessage = LocalizationResourceManager.Instance["RevUndoRetry"];
        }
    }

    public bool IsVisibleStop(ScheduleItemDto item) =>
        IsOverviewCurrent && DayStops.Any(s => ReferenceEquals(s.Item, item));

    internal Task AddToPeriodAsync(AgendaRow row) =>
        CanEditSelectedDay && row.AddPeriod is { } period && Timeline.Contains(row)
            ? OpenNewItemAsync(DateOnly.FromDateTime(row.Start), period)
            : Task.CompletedTask;

    internal Task AddPersonalPlanInGapAsync(DayGap gap) =>
        CanEditSelectedDay && !_sessionService.IsFreeMapPreview && Agenda.Any(row => row.Gap == gap)
            ? OpenNewItemAsync(DateOnly.FromDateTime(gap.Start), gap.Period, gap)
            : Task.CompletedTask;

    [RelayCommand]
    private Task AddToDayAsync()
    {
        if (!IsOverviewCurrent || _selectedDate is not { } date) return Task.CompletedTask;
        var period = Agenda.FirstOrDefault(row => row.Gap != null)?.Gap?.Period ?? "morning";
        return OpenNewItemAsync(date, period);
    }
}
