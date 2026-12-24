using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed record VisitSlot(DateTime Start, DateTime End, string Period)
{
    public string Label => $"{TripDayOverview.PeriodLabel(Period)}  ·  {Start:HH:mm} – {End:HH:mm}";
}

// Only the confirmed presentation travels to the day page. No editor or save command is retained.
internal sealed record VisitHeading(string Location, string Name, string Category, string Duration, ExploreFilter Kind);

internal sealed record VisitReceipt(long Version, Guid TripId, VisitHeading Heading, string Summary)
{
    public bool IsCurrent(AuthSessionService sessions) => sessions.ContextVersion == Version
        && sessions.CurrentTripId == TripId && sessions.CanEditItinerary && !sessions.MustChangePassword;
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
    internal bool PlaceSessionCurrent => !_closed && sessionService.CanEditItinerary && !sessionService.MustChangePassword
        && !sessionService.RequiresTripSetup && sessionService.CurrentTripId.HasValue
        && sessionService.ContextVersion == _sheetVersion && sessionService.SyncScope == _scope
        && sessionService.AccessDenials == _denials && _recommendation is { } place
        && (place.Id != Guid.Empty || !sessionService.IsFreeMapPreview && sessionService.CanSearchGooglePlaces)
        && CatalogAccess.Allows(CatalogAccess.Active(sessionService, bootstrapStore.CurrentEntitlements, Now), place);

    public IReadOnlyList<VisitSlot> Slots => _slots;
    public bool NoSlots => _sheetSchedule is not null && _slots.Count == 0;
    public bool CanChooseTime => _sheetSchedule is not null && _attempt is null && !_freeDaysElapsed;
    public bool ShowTimeFields => CanChooseTime && Step == VisitStep.Time && _customTime;
    public bool CanKeepPlace => _freeDaysElapsed && _recommendation is { } place && place.Id != Guid.Empty && _attempt is null;
    public bool ShowRetry => !IsBusy && !_closed && (_sheetSchedule is null || _attempt is not null);
    public string VisitBusyText => Text(HasLoaded && Step == VisitStep.Review ? "VisitSaving" : "VisitLoading");
    public string PickedDay => Date.ToString("dddd d MMM", LocalizationResourceManager.Instance.CurrentCulture);
    public string PlaceName => _recommendation?.Title ?? "";

    protected override void OnLoadStateChanged()
    {
        if (!IsPlaceSheet) return;
        OnPropertyChanged(nameof(ShowRetry));
        OnPropertyChanged(nameof(VisitBusyText));
    }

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
        OnPropertyChanged(nameof(Heading));
        return LoadAsync(async ct =>
        {
            if (!PlaceSessionCurrent) { ErrorMessage = Text("ItemEditingUnavailable"); return; }
            await InitializeAsync(recommendation, date, time);
            if (ct.IsCancellationRequested || !PlaceSessionCurrent) return;
            UseExactTime = false;
            OnPropertyChanged(nameof(PlaceName));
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
        _freeDaysElapsed = today > last;
        var first = today > schedule.StartsOn && today <= last ? today : schedule.StartsOn;
        MinimumDate = first.ToDateTime(TimeOnly.MinValue);
        MaximumDate = last.ToDateTime(TimeOnly.MinValue);
        if (_freeDaysElapsed)
        {
            RefreshSlots();
            ErrorMessage = Text(sessionService.IsFreeMapPreview ? "FreePlanningLockedDay" : "VisitOnlyUpcoming");
            return;
        }
        var selected = preferredDay is { } day && first <= day && day <= last ? day : first;
        if (preferredDay is null && _recommendation is { } place)
        {
            var city = ExploreCatalog.CityOf(place);
            var stay = _segments.FirstOrDefault(s => s.EndsOn >= first && s.StartsOn <= last
                && ExploreCatalog.Slug(s.City) == city);
            if (stay is not null && stay.StartsOn > first) selected = stay.StartsOn;
        }
        Date = selected.ToDateTime(TimeOnly.MinValue);
        RefreshSlots();
        if (preferredTime is { } hint && selected == preferredDay)
        {
            Time = hint.ToTimeSpan();
        }
        else if (_slots.FirstOrDefault() is { } slot) Time = slot.Start.TimeOfDay;
        if (_chosenDate == selected && _selectedMoment is not null) ShowStep(VisitStep.Time);
        else StartGuide(preferredDay);
    }

    private IEnumerable<DayGap> AvailableWindows()
    {
        if (_sheetSchedule is null || !ItineraryDurationInput.TryParse(DurationMinutes, out var value)
            || value is not int minutes) return [];
        return DayAgenda.Gaps(_sheetSchedule, DateOnly.FromDateTime(Date), Now, minutes);
    }

    internal void RefreshSlots()
    {
        _slots = [];
        if (!_freeDaysElapsed && _sheetSchedule is { } schedule
            && (!sessionService.IsFreeMapPreview || FreePlanningPolicy.CanPlanDate(schedule.StartsOn, DateOnly.FromDateTime(Date)))
            && ItineraryDurationInput.TryParse(DurationMinutes, out var value)
            && value is int duration && PlaceSessionCurrent)
        {
            var windows = AvailableWindows().Where(gap => _selectedMoment is null || gap.Period == _selectedMoment);
            _slots = windows.SelectMany(gap => Options(gap, duration)).Take(6).ToArray();
        }
        OnPropertyChanged(nameof(Slots));
        OnPropertyChanged(nameof(NoSlots));
        OnPropertyChanged(nameof(PickedDay));
        RefreshActions();
    }

    private IEnumerable<VisitSlot> Options(DayGap available, int duration)
    {
        var start = available.Start;
        var end = available.End;
        if (_requestedGap is { } requested && requested.Start.Date == available.Start.Date)
        {
            if (requested.Start > start) start = requested.Start;
            if (requested.End < end) end = requested.End;
        }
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
        OnPropertyChanged(nameof(IsReview));
        OnPropertyChanged(nameof(CanGoBack));
    }

    [RelayCommand]
    private void PickAnotherTime()
    {
        if (!ReadyToChoose || Step != VisitStep.Time) return;
        _customTime = true;
        if (!UseExactTime || !IsCompatibleTime())
            Time = DisplayChoices.FirstOrDefault(c => c.Suggested)?.Slot?.Start.TimeOfDay
                ?? _slots.FirstOrDefault()?.Start.TimeOfDay ?? DayAgenda.PeriodStart(PeriodKeys[_selectedPeriodIndex]);
        OnPropertyChanged(nameof(ShowTimeFields));
        OnPropertyChanged(nameof(CanPickCustom));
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
        if (Step != VisitStep.Review || !HasChosenDay || request.Date < DateOnly.FromDateTime(MinimumDate)
            || request.Date > DateOnly.FromDateTime(MaximumDate) || request.PeriodKey != _selectedMoment
            || _sheetSchedule is null || request.ExpectedTripId != _sheetSchedule.TripId
            || request.Date < DateOnly.FromDateTime(UpcomingActivitySelector.GetTripNow(_sheetSchedule.TimeZoneId, Now)))
        {
            ErrorMessage = Text("VisitOnlyUpcoming");
            return false;
        }
        if (!request.UseExactTime) return request.IsPersonalReservation != true;
        if (_sheetSchedule is { } schedule && request.ExpectedTripId == schedule.TripId
            && request.Date >= schedule.StartsOn && request.Date <= schedule.EndsOn
            && request.StartsAt is { } start && request.EndsAt is { } end && start < end
            && start.Ticks % TimeSpan.TicksPerMinute == 0 && request.DurationMinutes is int minutes
            && request.TimeZoneId == schedule.TimeZoneId)
        {
            var from = request.Date.ToDateTime(start);
            var to = request.Date.ToDateTime(end);
            if (FitsChosenPeriod(from, to) && (DayAgenda.Gaps(schedule, request.Date, Now, minutes)
                .Any(gap => gap.Start <= from && gap.End >= to) || AllowsCustomTime(schedule, from, to))) return true;
        }
        ShowStep(VisitStep.Time);
        ErrorMessage = Text("VisitSlotTaken");
        return false;
    }

    // Custom times also need to respect appointments that started on a prior day.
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

    internal void StopSheet()
    {
        _closed = true;
        CancelLoading();
        CancelPlaceSearch();
    }
}
