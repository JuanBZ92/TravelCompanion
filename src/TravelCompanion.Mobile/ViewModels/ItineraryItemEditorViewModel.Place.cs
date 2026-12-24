using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed record VisitSlot(DateTime Start, DateTime End, string Period)
{
    public string Label => $"{TripDayOverview.PeriodLabel(Period)}  ·  {Start:HH:mm} – {End:HH:mm}";
}

public sealed partial class ItineraryItemEditorViewModel
{
    private static string Text(string key) => LocalizationResourceManager.Instance[key];
    private DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();
    private TripScheduleDto? _sheetSchedule;
    private DayGap? _requestedGap;
    private long _sheetVersion;
    private long _denials;
    private string? _scope;
    private bool _closed;
    private bool _customTime;
    private bool _freeDaysElapsed;
    private ItineraryItemMutationRequest? _attempt;
    private IReadOnlyList<VisitSlot> _slots = [];

    public bool IsPlaceSheet { get; private set; }
    internal Action? DismissSheet { get; set; }
    internal Action? ShowAdvancedForm { get; set; }
    internal bool PlaceSessionCurrent => !_closed && sessionService.CanEditItinerary && !sessionService.MustChangePassword
        && !sessionService.RequiresTripSetup && sessionService.CurrentTripId.HasValue
        && sessionService.ContextVersion == _sheetVersion && sessionService.SyncScope == _scope
        && sessionService.AccessDenials == _denials && _recommendation is { } place
        && (place.Id != Guid.Empty || !sessionService.IsFreeMapPreview && sessionService.CanSearchGooglePlaces)
        && CatalogAccess.Allows(CatalogAccess.Active(sessionService, bootstrapStore.CurrentEntitlements, Now), place);

    public IReadOnlyList<VisitSlot> Slots => _slots;
    public bool NoSlots => _sheetSchedule is not null && _slots.Count == 0;
    public bool CanChooseTime => _sheetSchedule is not null && _attempt is null && !_freeDaysElapsed;
    public bool ShowTimeFields => CanChooseTime && _customTime;
    public bool CanKeepPlace => _recommendation is { } place && place.Id != Guid.Empty && _attempt is null;
    public bool ShowRetry => _sheetSchedule is null || _attempt is not null;
    public string PickedDay => Date.ToString("dddd d MMM", LocalizationResourceManager.Instance.CurrentCulture);
    public string PlaceName => _recommendation?.Title ?? "";
    public string QuickSummary => $"{PlaceName} · {DurationMinutes} min";

    private static string PlacePeriod(int hour) =>
        hour switch { < 5 => "night", < 12 => "morning", < 15 => "midday", < 20 => "afternoon", _ => "night" };

    internal Task InitializePlaceAsync(RecommendationDto recommendation, DateOnly? date = null, TimeOnly? time = null,
        DayGap? gap = null)
    {
        IsPlaceSheet = true;
        _requestedGap = gap;
        if (date.HasValue) Date = date.Value.ToDateTime(TimeOnly.MinValue);
        _sheetVersion = sessionService.ContextVersion;
        _denials = sessionService.AccessDenials;
        _scope = sessionService.SyncScope;
        _recommendation = recommendation;
        return LoadAsync(async ct =>
        {
            if (!PlaceSessionCurrent) { ErrorMessage = Text("ItemEditingUnavailable"); return; }
            await InitializeAsync(recommendation, date, time);
            if (ct.IsCancellationRequested || !PlaceSessionCurrent) return;
            UseExactTime = true;
            OnPropertyChanged(nameof(PlaceName));
            OnPropertyChanged(nameof(QuickSummary));
            OnPropertyChanged(nameof(CanKeepPlace));
            BindSchedule(date, time);
        });
    }

    private void BindSchedule(DateOnly? preferredDay, TimeOnly? preferredTime)
    {
        if (_sheetSchedule is not { } schedule || schedule.TripId != sessionService.CurrentTripId
            || schedule.Revision != _revision || schedule.StartsOn > schedule.EndsOn
            || !TimeZoneInfo.TryFindSystemTimeZoneById(schedule.TimeZoneId, out var zone))
        {
            _sheetSchedule = null;
            ErrorMessage ??= Text("ItemRefreshFailed");
            RefreshSlots();
            return;
        }
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, zone).DateTime);
        var last = sessionService.IsFreeMapPreview && !FreePlanningPolicy.CanPlanDate(schedule.StartsOn, schedule.EndsOn)
            ? schedule.StartsOn.AddDays(FreePlanningPolicy.MaximumDays - 1) : schedule.EndsOn;
        _freeDaysElapsed = sessionService.IsFreeMapPreview && today > last;
        var first = today > schedule.StartsOn && today <= last ? today : schedule.StartsOn;
        MinimumDate = first.ToDateTime(TimeOnly.MinValue);
        MaximumDate = last.ToDateTime(TimeOnly.MinValue);
        if (_freeDaysElapsed)
        {
            RefreshSlots();
            ErrorMessage = Text("FreePlanningLockedDay");
            return;
        }
        var selected = preferredDay is { } day && first <= day && day <= last ? day : first;
        if (preferredDay is null && _recommendation is { } place)
        {
            var city = CatalogSearch.Normalize(place.CitySlug ?? place.Neighborhood.Split(',')[0]);
            var stay = _segments.FirstOrDefault(s => s.EndsOn >= first && s.StartsOn <= last
                && CatalogSearch.Normalize(s.City) == city);
            if (stay is not null && stay.StartsOn > first) selected = stay.StartsOn;
        }
        Date = selected.ToDateTime(TimeOnly.MinValue);
        RefreshSlots();
        if (preferredTime is { } hint && selected == preferredDay)
        {
            Time = hint.ToTimeSpan();
            _customTime = true;
            OnPropertyChanged(nameof(ShowTimeFields));
        }
        else if (_slots.FirstOrDefault() is { } slot) Time = slot.Start.TimeOfDay;
    }

    internal void RefreshSlots()
    {
        _slots = [];
        if (!_freeDaysElapsed && _sheetSchedule is { } schedule
            && (!sessionService.IsFreeMapPreview || FreePlanningPolicy.CanPlanDate(schedule.StartsOn, DateOnly.FromDateTime(Date)))
            && ItineraryDurationInput.TryParse(DurationMinutes, out var value)
            && value is int duration && PlaceSessionCurrent)
        {
            var windows = DayAgenda.Gaps(schedule, DateOnly.FromDateTime(Date), Now, duration);
            _slots = windows.SelectMany(gap => Options(gap, duration)).Take(2).ToArray();
        }
        OnPropertyChanged(nameof(Slots));
        OnPropertyChanged(nameof(NoSlots));
        OnPropertyChanged(nameof(PickedDay));
        RefreshActions();
    }

    private IEnumerable<VisitSlot> Options(DayGap available, int duration)
    {
        if (_requestedGap is not { } requested || requested.Start.Date != available.Start.Date)
        {
            yield return new(available.Start, available.Start.AddMinutes(duration), available.Period);
            yield break;
        }
        var start = requested.Start > available.Start ? requested.Start : available.Start;
        var end = requested.End < available.End ? requested.End : available.End;
        while (start.AddMinutes(duration) <= end)
        {
            yield return new(start, start.AddMinutes(duration), available.Period);
            start = start.AddMinutes(duration);
        }
    }

    private void RefreshActions()
    {
        OnPropertyChanged(nameof(CanChooseTime));
        OnPropertyChanged(nameof(ShowTimeFields));
        OnPropertyChanged(nameof(CanKeepPlace));
        OnPropertyChanged(nameof(ShowRetry));
    }

    [RelayCommand]
    private async Task ChooseSlotAsync(VisitSlot? slot)
    {
        if (IsBusy || !PlaceSessionCurrent || !CanChooseTime || slot is null || !_slots.Contains(slot)) return;
        Time = slot.Start.TimeOfDay;
        await SaveAsync();
    }

    [RelayCommand]
    private void PickAnotherTime()
    {
        if (IsBusy || !PlaceSessionCurrent || !CanChooseTime) return;
        _customTime = !_customTime;
        OnPropertyChanged(nameof(ShowTimeFields));
    }

    private bool ValidateSlot(ItineraryItemMutationRequest request)
    {
        if (sessionService.IsFreeMapPreview && (_sheetSchedule is null
            || !FreePlanningPolicy.CanPlanDate(_sheetSchedule.StartsOn, request.Date)))
        {
            RefreshSlots();
            ErrorMessage = Text("FreePlanningLockedDay");
            return false;
        }
        // An acknowledgement may have been lost. The original slot may now
        // appear busy because our own visit already occupies it.
        if (_attempt is not null)
            return ItineraryCreationIdentity.ContentHash(_attempt) == ItineraryCreationIdentity.ContentHash(request);
        if (_sheetSchedule is { } schedule && request.ExpectedTripId == schedule.TripId
            && request.Date >= schedule.StartsOn && request.Date <= schedule.EndsOn
            && request.StartsAt is { } start && request.EndsAt is { } end && start < end
            && start.Ticks % TimeSpan.TicksPerMinute == 0 && request.DurationMinutes is int minutes
            && request.TimeZoneId == schedule.TimeZoneId)
        {
            var from = request.Date.ToDateTime(start);
            var to = request.Date.ToDateTime(end);
            if (DayAgenda.Gaps(schedule, request.Date, Now, minutes).Any(gap => gap.Start <= from && gap.End >= to)
                || _customTime && AllowsCustomTime(schedule, from, to)) return true;
        }
        RefreshSlots();
        ErrorMessage = Text("VisitSlotTaken");
        return false;
    }

    // Explicit times can straddle two suggested periods. They still must fit
    // in the actual day, including appointments that started on a prior day.
    private bool AllowsCustomTime(TripScheduleDto schedule, DateTime from, DateTime to)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(schedule.TimeZoneId, out var zone)
            || from < TimeZoneInfo.ConvertTime(Now, zone).DateTime) return false;
        foreach (var item in schedule.Items.Where(i => i.HasExactTime))
        {
            var end = TravelTimeWindowPolicy.CommitmentEnd(item.Type, item.Date, item.StartsAt,
                item.EndsOn, item.EndsAt, item.DurationMinutes);
            if (!TravelTimeWindowPolicy.TryConvertToTripTime(item.Date.ToDateTime(item.StartsAt), item.TimeZoneId,
                    zone, out var start) || !TravelTimeWindowPolicy.TryConvertToTripTime(end, item.TimeZoneId, zone, out var finish)
                || start < to && finish > from) return false;
        }
        return true;
    }

    private void RememberAttempt(ItineraryItemMutationRequest? request)
    {
        _attempt = request;
        RefreshActions();
    }

    [RelayCommand]
    private Task RetryPlaceAsync()
    {
        if (IsBusy || !PlaceSessionCurrent) return Task.CompletedTask;
        return _attempt is not null ? SaveAsync() : LoadAsync(ReloadSlotsAsync);
    }

    private async Task ReloadSlotsAsync(CancellationToken ct)
    {
        _sheetSchedule = null;
        await LoadSetupAsync();
        if (ct.IsCancellationRequested || !PlaceSessionCurrent) return;
        BindSchedule(DateOnly.FromDateTime(Date), null);
    }

    [RelayCommand]
    private Task KeepPlaceAsync() => LoadAsync(async ct =>
    {
        if (!PlaceSessionCurrent || !CanKeepPlace || _recommendation is not { } place) return;
        var savedPlaces = favorites ?? new FavoritesService(sessionService, apiClient);
        await savedPlaces.SaveAsync(place.Id);
        if (ct.IsCancellationRequested || !PlaceSessionCurrent) return;
        if (!savedPlaces.IsFavorite(place.Id)) { ErrorMessage = Text("PlaceUnavailable"); return; }
        await CancelAsync();
    });

    [RelayCommand]
    private async Task OpenFullEditorAsync()
    {
        if (IsBusy || !PlaceSessionCurrent || !CanChooseTime || _recommendation is not { } place) return;
        if (ShowAdvancedForm is not null)
        {
            IsPlaceSheet = false;
            SelectPeriod(PlacePeriod(Time.Hours));
            ShowAdvancedForm();
            return;
        }
        var args = new ShellNavigationQueryParameters
        {
            ["Recommendation"] = place,
            ["Date"] = DateOnly.FromDateTime(Date),
            ["SuggestedStartTime"] = TimeOnly.FromTimeSpan(Time)
        };
        if (DismissSheet is not null) { StopSheet(); DismissSheet(); }
        await Shell.Current.GoToAsync(nameof(ItineraryItemEditorPage), args);
    }

    internal void StopSheet()
    {
        _closed = true;
        CancelLoading();
        CancelPlaceSearch();
    }
}
