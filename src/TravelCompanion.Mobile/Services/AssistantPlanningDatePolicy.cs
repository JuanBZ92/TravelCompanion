using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public static class AssistantPlanningDatePolicy
{
    public static bool ShouldPreserveSelection(DateOnly selectedDate, DateOnly firstAllowedDate,
        DateOnly lastAllowedDate, bool selectedByTraveler, bool isFullDayFlow) =>
        (selectedByTraveler || isFullDayFlow)
        && selectedDate >= firstAllowedDate && selectedDate <= lastAllowedDate;

    public static string? CityForDate(DateOnly date, Guid? tripId, TripScheduleDto? schedule,
        BuilderTripSetupDto? setup)
    {
        if (tripId is null || schedule is null || schedule.TripId != tripId
            || date < schedule.StartsOn || date > schedule.EndsOn) return null;

        if (setup is { IsConfigured: true } && setup.TripId == tripId
            && TripDayOverview.DayBases(setup).TryGetValue(date, out var segment)
            && !string.IsNullOrWhiteSpace(segment.City)) return segment.City;

        // A transfer is recorded in its departure city. From that day onward
        // use the arrival city, even when the next few days have no plans.
        var previous = schedule.Items.Where(item => item.Date <= date
                && (!string.IsNullOrWhiteSpace(item.City) || !string.IsNullOrWhiteSpace(item.TransferDestinationCity)))
            .OrderByDescending(item => item.Date)
            .ThenByDescending(item => !string.IsNullOrWhiteSpace(item.TransferDestinationCity))
            .ThenByDescending(item => item.StartsAt).FirstOrDefault();
        if (previous is not null)
            return string.IsNullOrWhiteSpace(previous.TransferDestinationCity) ? previous.City : previous.TransferDestinationCity;
        return schedule.Items.Where(item => item.Date > date && !string.IsNullOrWhiteSpace(item.City))
            .OrderBy(item => item.Date).ThenBy(item => item.StartsAt).FirstOrDefault()?.City;
    }
}
