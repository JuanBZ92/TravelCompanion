using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;

namespace TravelCompanion.Mobile.ViewModels;

public enum VisitStep { Day, Period, Time, Booking, Review }

public sealed record VisitChoice(string Label, DateOnly? Day = null, string? Period = null,
    VisitSlot? Slot = null, bool? Booking = null, VisitStep? Edit = null, string? Icon = null, bool Suggested = false)
{
    public string Caption => Suggested ? $"{Label} · {LocalizationResourceManager.Instance["VisitSuggested"]}" : Label;
    public string? NightIcon => Icon?.Replace(".png", "_night.png");
}

public sealed partial class ItineraryItemEditorViewModel
{
    private bool _allDays;
    private bool _editingReview;
    private bool _needsBookingTime;
    private string? _selectedMoment;
    private string? _initialPeriod;
    private bool _selectedBooking;
    private DateOnly? _chosenDate;
    private bool HasChosenDay => _chosenDate == DateOnly.FromDateTime(Date);

    public VisitStep Step { get; private set; }
    public bool CanGoBack => CanChooseTime && (Step != VisitStep.Day || _editingReview);
    public bool IsReview => Step == VisitStep.Review && CanChooseTime;
    public bool CanPickCustom => Step == VisitStep.Time && !_customTime;
    public bool NeedsBookingTime => Step == VisitStep.Time && _selectedBooking && IsPersonalReservation;
    public bool ShowNoSuggestions => Step == VisitStep.Time && NoSlots;
    public bool CanShowAllDays { get; private set; }
    public IReadOnlyList<VisitChoice> Choices { get; private set; } = [];
    public string Question => Text(Step switch
    {
        VisitStep.Day => "VisitWhichDay", VisitStep.Period => "VisitWhichPeriod",
        VisitStep.Time => NeedsBookingTime ? "VisitExactRequired" : "VisitWhichTime",
        VisitStep.Booking => "VisitWhichBooking", _ => "VisitReview"
    });
    public string SelectedContext => Step switch
    {
        VisitStep.Day or VisitStep.Review => string.Empty,
        VisitStep.Period => PickedDay,
        VisitStep.Time => $"{PickedDay} · {SelectedPeriod}",
        _ => $"{PickedDay} · {SelectedPeriod} · {ChosenTime}"
    };
    public bool ShowContext => SelectedContext.Length > 0;
    private string ChosenTime => UseExactTime ? Time.ToString(@"hh\:mm") : Text("VisitNoFixedTime");

    private void StartGuide(DateOnly? requestedDate)
    {
        var selected = DateOnly.FromDateTime(Date);
        var gap = _requestedGap;
        if (gap is not null && requestedDate == selected && PeriodKeys.Contains(gap.Period))
        {
            _chosenDate = selected;
            _initialPeriod = _selectedMoment = gap.Period;
            SelectPeriod(gap.Period);
            ShowStep(VisitStep.Time);
        }
        else
        {
            _requestedGap = null;
            ShowStep(VisitStep.Day);
        }
    }

    private IReadOnlyList<VisitChoice> DayChoices()
    {
        var city = _recommendation is null ? "" : ExploreCatalog.CityOf(_recommendation);
        var days = new List<VisitChoice>();
        var culture = LocalizationResourceManager.Instance.CurrentCulture;
        for (var date = MinimumDate; date <= MaximumDate; date = date.AddDays(1))
        {
            var day = DateOnly.FromDateTime(date);
            var cities = TripCityScope.ForDate(_segments, day);
            var match = city.Length > 0 && cities.Any(c => ExploreCatalog.Slug(c) == city);
            var label = date.ToString("ddd d MMM", culture);
            if (cities.Count > 0) label += " · " + string.Join(" / ", cities);
            days.Add(new(label, Day: day, Suggested: match));
            if (date == MaximumDate) break;
        }
        var matching = days.Where(d => d.Suggested).ToArray();
        CanShowAllDays = !_allDays && matching.Length > 0 && matching.Length != days.Count;
        return CanShowAllDays ? matching : days;
    }

    private IReadOnlyList<VisitChoice> PeriodChoices()
    {
        string[] icons = ["rev_calendar.png", "rev_utensils.png", "rev_sparkles.png", "rev_bed.png"];
        string[] order = (_recommendation is null ? ExploreFilter.All : ExploreCatalog.Category(_recommendation)) switch
        {
            ExploreFilter.Food => ["midday", "night", "afternoon", "morning"],
            ExploreFilter.Tea => ["afternoon", "morning", "midday", "night"],
            _ => ["morning", "afternoon", "midday", "night"]
        };
        var available = AvailableWindows().Select(g => g.Period).ToHashSet();
        var preferred = order.FirstOrDefault(available.Contains);
        return PeriodKeys.Select((key, index) => new VisitChoice(_periods[index], Period: key,
            Icon: icons[index], Suggested: key == preferred)).ToArray();
    }

    private void ShowStep(VisitStep step)
    {
        Step = step;
        ErrorMessage = null;
        _customTime = false;
        CanShowAllDays = false;
        if (step == VisitStep.Time) RefreshSlots();
        Choices = step switch
        {
            VisitStep.Day => DayChoices(),
            VisitStep.Period => PeriodChoices(),
            VisitStep.Time => _slots.Select(slot => new VisitChoice(slot.Label, Slot: slot))
                .Concat(NeedsBookingTime ? [] : new[] { new VisitChoice(Text("VisitNoFixedTime")) }).ToArray(),
            VisitStep.Booking => [new(Text("VisitWithBooking"), Booking: true), new(Text("VisitWithoutBooking"), Booking: false)],
            _ => [new(PickedDay, Edit: VisitStep.Day), new(SelectedPeriod, Edit: VisitStep.Period),
                  new(ChosenTime, Edit: VisitStep.Time),
                  new(Text(IsPersonalReservation ? "VisitWithBooking" : "VisitWithoutBooking"), Edit: VisitStep.Booking)]
        };
        foreach (var name in new[] { nameof(Step), nameof(Choices), nameof(Question), nameof(SelectedContext),
            nameof(ShowContext), nameof(CanShowAllDays), nameof(CanPickCustom), nameof(NeedsBookingTime),
            nameof(ShowTimeFields), nameof(ShowNoSuggestions), nameof(CanGoBack), nameof(IsReview) })
            OnPropertyChanged(name);
    }

    [RelayCommand]
    private void ShowAllDays()
    {
        if (Step != VisitStep.Day || !CanShowAllDays || !ReadyToChoose) return;
        _allDays = true;
        ShowStep(VisitStep.Day);
    }

    private bool ReadyToChoose => CanChooseTime && PlaceSessionCurrent && !IsBusy;

    [RelayCommand]
    private void ChooseVisit(VisitChoice? choice)
    {
        // Ignore double taps arriving from the previous question.
        if (!ReadyToChoose || choice is null || !Choices.Any(item => ReferenceEquals(item, choice))) return;
        switch (Step)
        {
            case VisitStep.Day when choice.Day is { } day:
                if (_chosenDate != day) _requestedGap = null;
                _chosenDate = day;
                Date = day.ToDateTime(TimeOnly.MinValue);
                if (_editingReview && _selectedMoment is not null) ReviewIfCompatible();
                else ShowStep(VisitStep.Period);
                break;
            case VisitStep.Period when choice.Period is { } moment:
                if (moment != _initialPeriod) _requestedGap = null;
                _selectedMoment = moment;
                SelectPeriod(moment);
                if (_editingReview) ReviewIfCompatible();
                else ShowStep(VisitStep.Time);
                break;
            case VisitStep.Time:
                if (choice.Slot is { } slot)
                {
                    if (!_slots.Contains(slot)) return;
                    Time = slot.Start.TimeOfDay;
                }
                SelectTime(choice.Slot is not null);
                break;
            case VisitStep.Booking when choice.Booking is { } booking:
                _selectedBooking = true;
                IsPersonalReservation = booking;
                _needsBookingTime = booking && !UseExactTime;
                ShowStep(_needsBookingTime ? VisitStep.Time : VisitStep.Review);
                break;
            case VisitStep.Review when choice.Edit is { } edit:
                _editingReview = true;
                ShowStep(edit);
                break;
        }
    }

    private void ReviewIfCompatible()
    {
        var compatible = !UseExactTime || IsCompatibleTime();
        ShowStep(compatible ? VisitStep.Review : VisitStep.Time);
    }

    private bool IsCompatibleTime()
    {
        if (_sheetSchedule is null || !HasChosenDay || !IsValidStart() || DayAgenda.PeriodAt(Time.Hours) != _selectedMoment
            || !ItineraryDurationInput.TryParse(DurationMinutes, out var duration) || duration is not int minutes) return false;
        var start = Date.Date.Add(Time);
        var end = start.AddMinutes(minutes);
        return end.Date == start.Date && AllowsCustomTime(_sheetSchedule, start, end);
    }

    private void SelectTime(bool exact)
    {
        if (!exact && NeedsBookingTime) return;
        if (exact && !IsCompatibleTime())
        {
            ErrorMessage = Text("VisitSlotTaken");
            return;
        }
        UseExactTime = exact;
        _needsBookingTime = false;
        ShowStep(_selectedBooking ? VisitStep.Review : VisitStep.Booking);
    }

    [RelayCommand]
    private void ApplyCustomTime()
    {
        if (ReadyToChoose && Step == VisitStep.Time && _customTime) SelectTime(true);
    }

    [RelayCommand]
    internal void PreviousVisitStep()
    {
        if (!ReadyToChoose || !CanGoBack) return;
        if (_needsBookingTime && Step == VisitStep.Time)
        {
            _needsBookingTime = false;
            ShowStep(VisitStep.Booking);
            return;
        }
        if (_editingReview && Step != VisitStep.Review && (!UseExactTime || IsCompatibleTime())
            && (!IsPersonalReservation || UseExactTime))
        {
            _editingReview = false;
            ShowStep(VisitStep.Review);
            return;
        }
        _editingReview = false;
        if (Step is VisitStep.Booking or VisitStep.Review) _selectedBooking = false;
        ShowStep(Step switch
        {
            VisitStep.Review => VisitStep.Booking, VisitStep.Booking => VisitStep.Time,
            VisitStep.Time => VisitStep.Period, _ => VisitStep.Day
        });
    }
}
