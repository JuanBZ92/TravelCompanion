using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class ScheduleViewModel
{
    private (Guid? User, Guid? Trip)? _dismissedDeparture;
    private TripScheduleDto? _departureSchedule;
    private KeyValuePair<DateOnly, string>[] _departureCities = [];
    private DateOnly _departureToday;
    private string? _departureCulture;
    private DepartureSummary? _departure;

    public DepartureSummary? Departure
    {
        get => _departure;
        private set
        {
            if (SetProperty(ref _departure, value)) OnPropertyChanged(nameof(ShowDepartureCover));
        }
    }

    public bool ShowDepartureCover => Departure is not null;

    // Date links can arrive before the first local schedule has been read.
    public void DismissDepartureCover()
    {
        _dismissedDeparture = (_sessionService.CurrentUserId, _sessionService.CurrentTripId);
        HideDepartureCover();
    }

    public void ResetDepartureCover()
    {
        _dismissedDeparture = null;
        HideDepartureCover();
    }

    private void HideDepartureCover()
    {
        _departureSchedule = null;
        _departureCities = [];
        Departure = null;
    }

    public void RefreshDepartureCover() => RefreshDepartureCover(DateTimeOffset.UtcNow);

    internal void RefreshDepartureCover(DateTimeOffset instant)
    {
        if (!IsOverviewCurrent || _overviewSchedule is not { } schedule || schedule.TripId != _tripId
            || _dismissedDeparture == (_overviewUserId, _tripId)
            || schedule.EndsOn < schedule.StartsOn || !_sessionService.HasKnownValidAccess
            || _sessionService.MustChangePassword || _sessionService.RequiresTripSetup
            || _sessionService.TrialState is TrialAccessState.Expired or TrialAccessState.Revoked or TrialAccessState.NoAccess
            || _sessionService.IsTrial && _sessionService.FreePolicy == FreeAccessPolicy.TimedTrial
                && _sessionService.TrialDraftExpiresAtUtc is { } expiry && expiry <= instant)
        {
            HideDepartureCover();
            return;
        }

        var today = TripAppearance.Today(instant);
        if (today >= schedule.StartsOn)
        {
            var wasVisible = _departureSchedule?.TripId == schedule.TripId;
            HideDepartureCover();
            if (wasVisible && today <= schedule.EndsOn && _selectedDate != today)
                _ = OpenDepartureDayAsync(today);
            return;
        }

        // A visible itinerary already ticks every second. Rebuild only on an actual change.
        var language = LocalizationResourceManager.Instance.CurrentCulture.Name;
        if (ReferenceEquals(_departureSchedule, schedule) && today == _departureToday
            && language == _departureCulture && _citiesByDate.SequenceEqual(_departureCities)) return;
        _departureSchedule = schedule;
        _departureToday = today;
        _departureCulture = language;
        _departureCities = _citiesByDate.ToArray();
        Departure = DepartureSummary.Create(schedule, today, _departureCities);
    }

    private async Task OpenDepartureDayAsync(DateOnly date)
    {
        try { await SelectInitialDateAsync(date); }
        catch (OperationCanceledException) { }
        catch (Exception error) { ClientDiagnostics.Record("departure_day_load_failed", exception: error); }
    }
}

public sealed record DepartureSummary(
    string DaysToGo, string CountdownLabel, string Dates, string Cities,
    string ItineraryCount, string BookingsCount)
{
    public string CountdownDescription => $"{DaysToGo} {CountdownLabel}";
    public string ItineraryDescription => $"{LocalizationResourceManager.Instance["TabToday"]} · {ItineraryCount}";
    public string ReservationsDescription => $"{LocalizationResourceManager.Instance["TripSearchReservations"]} · {BookingsCount}";

    internal static DepartureSummary Create(TripScheduleDto schedule, DateOnly today,
        IEnumerable<KeyValuePair<DateOnly, string>> bases)
    {
        var resources = LocalizationResourceManager.Instance;
        var culture = resources.CurrentCulture;
        var start = schedule.StartsOn;
        var end = schedule.EndsOn;
        var daysToGo = start.DayNumber - today.DayNumber;
        var duration = end.DayNumber - start.DayNumber + 1;
        var dateFormat = resources["DepartureFullDate"];
        var dates = end.ToString(dateFormat, culture);
        if (start != end)
        {
            var first = start.ToString(start.Year == end.Year ? resources["DepartureShortDate"] : dateFormat, culture);
            dates = $"{first} – {dates}";
        }

        var cities = bases.Where(pair => pair.Key >= start && pair.Key <= end)
            .Concat(schedule.Items.OrderBy(item => item.StartsAt)
                .Where(item => item.Date >= start && item.Date <= end)
                .Select(item => KeyValuePair.Create(item.Date, item.City)))
            .OrderBy(pair => pair.Key)
            .Where(pair => !string.IsNullOrWhiteSpace(pair.Value))
            .Select(pair => pair.Value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase);
        var route = string.Join(" · ", cities);
        var bookings = schedule.Items.Where(ReservationPresentation.IsBooking).DistinctBy(item => item.Id).Count();
        return new(daysToGo.ToString(culture), resources[daysToGo == 1 ? "DepartureOneDay" : "DepartureDays"],
            dates, route.Length > 0 ? route : schedule.DestinationName,
            duration == 1 ? resources["PlannerOneDay"] : string.Format(culture, resources["PlannerDays"], duration),
            bookings.ToString(culture));
    }
}
