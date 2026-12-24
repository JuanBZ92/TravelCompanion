using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;

namespace TravelCompanion.Mobile.ViewModels;

public enum VisitStep { Day, Period, Time, Booking, Review }

public sealed record VisitChoice(string Label, DateOnly? Day = null, string? Period = null,
    VisitSlot? Slot = null, bool? Booking = null, VisitStep? Edit = null, string? Detail = null,
    bool Suggested = false, bool Picked = false)
{
    public string Weekday => Day is { } date
        ? Culture.TextInfo.ToTitleCase(date.ToString("ddd", Culture).TrimEnd('.')) : "";
    public string DayNumber => Day?.Day.ToString(Culture) ?? "";
    private static CultureInfo Culture => LocalizationResourceManager.Instance.CurrentCulture;
}

public sealed partial class ItineraryItemEditorViewModel
{
    private bool _editingReview;
    private bool _needsBookingTime;
    private bool _choseTime;
    private TimeSpan? _acceptedTime;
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
    public bool AllDays { get; private set; }
    public bool CanShowAllDays => Step == VisitStep.Day && Choices.Count > DisplayChoices.Count;
    private bool LimitedDates => _sheetSchedule is { } schedule &&
        (DateOnly.FromDateTime(MinimumDate) > schedule.StartsOn || DateOnly.FromDateTime(MaximumDate) < schedule.EndsOn);
    public string ToggleDaysText => AllDays ? Text("VisitOnlySuggested") :
        string.Format(Culture, Text(LimitedDates ? "VisitShowAvailableDays" : "VisitShowDays"), Choices.Count);
    public IReadOnlyList<VisitChoice> Choices { get; private set; } = [];
    public IReadOnlyList<VisitChoice> DisplayChoices { get; private set; } = [];
    public IReadOnlyList<VisitChoice> ExtraDays { get; private set; } = [];
    public VisitChoice? FlexibleChoice { get; private set; }
    private static CultureInfo Culture => LocalizationResourceManager.Instance.CurrentCulture;
    private static bool Spanish => Culture.TwoLetterISOLanguageName == "es";
    private ExploreFilter Kind => _recommendation is null ? ExploreFilter.All : ExploreCatalog.Category(_recommendation);
    internal VisitHeading Heading => new(PlaceLocation, PlaceName, PlaceCategory,
        _recommendation is { } place ? $"{Math.Max(15, place.SuggestedDurationMinutes)} min" : "", Kind);
    private string PlaceCategory => Kind switch
    {
        ExploreFilter.Tea => Text("ExploreTea"),
        ExploreFilter.Food => Text("ExploreFood"),
        ExploreFilter.Walk => Text("ExploreWalk"),
        _ => _recommendation?.Category ?? ""
    };
    private string PlaceLocation
    {
        get
        {
            if (_recommendation is not { } place) return "";
            if (place.Id == Guid.Empty) return place.Locality ?? "";
            var parts = place.Neighborhood.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var city = PlaceCity;
            var area = parts.FirstOrDefault(part => part is not ("Japan" or "Japón" or "日本")
                && ExploreCatalog.Slug(part) != ExploreCatalog.Slug(city));
            return new BuilderDestination(city, area).Label;
        }
    }

    private string PlaceCity
    {
        get
        {
            if (_recommendation is not { } place) return "";
            var city = place.Id == Guid.Empty ? ExploreCatalog.Slug(place.Locality) : ExploreCatalog.CityOf(place);
            return Culture.TextInfo.ToTitleCase(city.Replace('-', ' '));
        }
    }

    public string Eyebrow { get; private set; } = "";
    public string GuideCopy { get; private set; } = "";
    private string ChosenDay
    {
        get
        {
            var weekday = Culture.TextInfo.ToTitleCase(Date.ToString("ddd", Culture).TrimEnd('.'));
            return weekday + Date.ToString(Spanish ? " d 'de' MMMM" : ", MMMM d", Culture);
        }
    }
    private string BookingLabel => Text(IsPersonalReservation ? "VisitWithBooking" : "VisitWithoutBooking");
    public string SuccessSummary => $"{ChosenDay} · {SelectedPeriod}\n{ChosenTime} · {BookingLabel}";
    public string Question => Text(Step switch
    {
        VisitStep.Day => "VisitWhichDay", VisitStep.Period => "VisitWhichPeriod",
        VisitStep.Time => NeedsBookingTime ? "VisitExactRequired" : "VisitWhichTime",
        VisitStep.Booking => "VisitWhichBooking", _ => "VisitReview"
    });
    public string SelectedContext => $"{ChosenDay} · {SelectedPeriod}";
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

    private void BuildDayChoices(bool returning)
    {
        var city = PlaceCity;
        var slug = ExploreCatalog.Slug(city);
        var days = new List<VisitChoice>();
        var matching = new List<VisitChoice>();
        for (var date = MinimumDate; date <= MaximumDate; date = date.AddDays(1))
        {
            var day = DateOnly.FromDateTime(date);
            var cities = TripCityScope.ForDate(_segments, day);
            var detail = string.Join(" / ", cities.Select(c => new BuilderDestination(c).Label));
            var choice = new VisitChoice(date.ToString("ddd d MMM", Culture), Day: day, Detail: detail, Picked: day == _chosenDate);
            days.Add(choice);
            if (slug.Length > 0 && cities.Any(c => ExploreCatalog.Slug(c) == slug)) matching.Add(choice);
            if (date == MaximumDate) break;
        }
        var primary = (matching.Count == 0 ? days : matching).Take(3).ToArray();
        if (primary.Length > 0)
        {
            var index = primary.Length / 2;
            var preferred = primary[index] with { Suggested = true };
            days[days.IndexOf(primary[index])] = preferred;
            primary[index] = preferred;
        }
        Choices = days;
        DisplayChoices = primary;
        if (returning && _chosenDate.HasValue && !primary.Any(d => d.Picked)) AllDays = true;
        ExtraDays = AllDays ? days.Except(primary).ToArray() : [];
        var months = primary.Select(c => c.Day!.Value.ToString("MMMM", Culture)).Distinct();
        Eyebrow = string.Join(" · ", months.Append(Text("VisitSuggestedDays")));
        GuideCopy = DescribeStay(matching, new BuilderDestination(city).Label);
    }

    private string DescribeStay(List<VisitChoice> days, string city)
    {
        if (days.Count == 0) return Text("VisitChooseDay");
        var first = days[0].Day!.Value;
        var last = days[^1].Day!.Value;
        // A city can occur in two separate stays. Do not claim the traveler stays there in between.
        if (last.DayNumber - first.DayNumber + 1 != days.Count) return Text("VisitChooseDay");
        var full = Spanish ? "d 'de' MMMM" : "MMMM d";
        if (first == last) return string.Format(Culture, Text(LimitedDates ? "VisitPlanOn" : "VisitStayOn"),
            city, first.ToString(full, Culture));
        var start = first.Month == last.Month && Spanish ? first.Day.ToString(Culture) : first.ToString(full, Culture);
        return string.Format(Culture, Text(LimitedDates ? "VisitPlanRange" : "VisitStayRange"),
            city, start, last.ToString(full, Culture));
    }

    private void BuildPeriodChoices()
    {
        string[] order = Kind switch
        {
            ExploreFilter.Food => ["midday", "night", "afternoon", "morning"],
            ExploreFilter.Tea => ["afternoon", "morning", "midday", "night"],
            _ => ["morning", "afternoon", "midday", "night"]
        };
        var available = AvailableWindows().Select(g => g.Period).ToHashSet();
        var preferred = order.FirstOrDefault(available.Contains);
        var day = DateOnly.FromDateTime(Date);
        Choices = DisplayChoices = PeriodKeys.Select((key, index) => new VisitChoice(_periods[index], Period: key,
            Detail: DayAgenda.OccupiedPeriod(day, key).Range, Suggested: key == preferred, Picked: key == _selectedMoment)).ToArray();
        Eyebrow = ChosenDay;
        GuideCopy = preferred switch
        {
            null => "",
            "afternoon" when Kind == ExploreFilter.Tea => Text("VisitTeaHint"),
            _ => string.Format(Culture, Text("VisitPeriodHint"), TripDayOverview.PeriodLabel(preferred))
        };
    }

    private void BuildTimeChoices()
    {
        RefreshSlots();
        var times = _slots.Select(slot => new VisitChoice(slot.Start.ToString("HH:mm", Culture), Slot: slot,
            Picked: _choseTime && UseExactTime && slot.Start.TimeOfDay == Time)).ToArray();
        if (times.Length > 0)
        {
            var middle = times.Length / 2;
            times[middle] = times[middle] with { Suggested = true };
        }
        // Keep a selected slot visible after returning to an earlier step.
        DisplayChoices = times.Length <= 3 ? times :
            [times[0], times[1..^1].FirstOrDefault(t => t.Picked) ?? times[times.Length / 2], times[^1]];
        FlexibleChoice = NeedsBookingTime ? null : new VisitChoice(Text("VisitNoFixedTime"), Picked: _choseTime && !UseExactTime);
        Choices = FlexibleChoice is null ? times : [.. times, FlexibleChoice];
        Eyebrow = SelectedContext;
        GuideCopy = NeedsBookingTime ? Text("VisitExactHint") : NoSlots ? ""
            : string.Format(Culture, Text("VisitTimeHint"), DurationMinutes);
    }

    private void ShowStep(VisitStep step)
    {
        var previous = Step;
        Step = step;
        ErrorMessage = null;
        _customTime = false;
        ExtraDays = [];
        FlexibleChoice = null;
        switch (step)
        {
            case VisitStep.Day:
                BuildDayChoices(previous != VisitStep.Day);
                break;
            case VisitStep.Period:
                BuildPeriodChoices();
                break;
            case VisitStep.Time:
                BuildTimeChoices();
                break;
            case VisitStep.Booking:
                Eyebrow = SelectedContext;
                GuideCopy = string.Format(Culture, Text("VisitBookingHint"), ChosenTime);
                Choices = DisplayChoices =
                    [new(Text("VisitWithoutBooking"), Booking: false, Picked: _selectedBooking && !IsPersonalReservation),
                     new(Text("VisitWithBooking"), Booking: true, Picked: _selectedBooking && IsPersonalReservation)];
                break;
            case VisitStep.Review:
                Eyebrow = Text("VisitYourTrip");
                GuideCopy = Text("VisitReviewHint");
                Choices = DisplayChoices =
                    [new(ChosenDay, Edit: VisitStep.Day, Detail: Text("VisitDay")),
                     new(SelectedPeriod, Edit: VisitStep.Period, Detail: Text("VisitPeriodLabel")),
                     new(ChosenTime, Edit: VisitStep.Time, Detail: Text("VisitHourLabel")),
                     new(BookingLabel, Edit: VisitStep.Booking, Detail: Text("VisitBookingLabel"))];
                break;
        }
        foreach (var name in new[] { nameof(Step), nameof(Choices), nameof(Question), nameof(SelectedContext),
            nameof(Eyebrow), nameof(GuideCopy), nameof(ToggleDaysText), nameof(AllDays), nameof(ExtraDays),
            nameof(DisplayChoices), nameof(FlexibleChoice), nameof(SuccessSummary),
            nameof(CanShowAllDays), nameof(CanPickCustom), nameof(NeedsBookingTime),
            nameof(ShowTimeFields), nameof(ShowNoSuggestions), nameof(CanGoBack), nameof(IsReview) })
            OnPropertyChanged(name);
    }

    [RelayCommand]
    private void ShowAllDays()
    {
        if (Step != VisitStep.Day || !CanShowAllDays || !ReadyToChoose) return;
        AllDays = !AllDays;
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
                if (_selectedMoment != moment && !_editingReview) _choseTime = false;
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

    private bool IsCompatibleTime() => IsCompatibleTime(out _);

    private bool IsCompatibleTime(out bool outsidePeriod)
    {
        outsidePeriod = false;
        if (_sheetSchedule is null || !HasChosenDay || !IsValidStart()
            || !ItineraryDurationInput.TryParse(DurationMinutes, out var duration) || duration is not int minutes) return false;
        var start = Date.Date.Add(Time);
        var end = start.AddMinutes(minutes);
        outsidePeriod = !FitsChosenPeriod(start, end);
        return !outsidePeriod && AllowsCustomTime(_sheetSchedule, start, end);
    }

    private bool FitsChosenPeriod(DateTime from, DateTime to)
    {
        if (_selectedMoment is null) return false;
        var period = DayAgenda.OccupiedPeriod(DateOnly.FromDateTime(from), _selectedMoment);
        return from >= period.Start && to <= period.End;
    }

    private void SelectTime(bool exact)
    {
        if (!exact && NeedsBookingTime) return;
        if (exact && !IsCompatibleTime(out var outsidePeriod))
        {
            ErrorMessage = outsidePeriod ? string.Format(Culture, Text("VisitFitHint"), DurationMinutes) : Text("VisitSlotTaken");
            return;
        }
        _choseTime = true;
        UseExactTime = exact;
        _acceptedTime = exact ? Time : null;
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
        // The native clock updates its binding before the separate "Choose this time" action.
        if (_customTime && _acceptedTime is { } accepted) Time = accepted;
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
        if (Step == VisitStep.Booking) _selectedBooking = false;
        ShowStep(Step switch
        {
            VisitStep.Review => VisitStep.Booking, VisitStep.Booking => VisitStep.Time,
            VisitStep.Time => VisitStep.Period, _ => VisitStep.Day
        });
    }
}
