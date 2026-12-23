using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

internal static class ReservationPresentation
{
    public static bool HasCode(ScheduleItemDto item) => !string.IsNullOrWhiteSpace(item.ConfirmationCode)
        && !string.Equals(item.ConfirmationCode.Trim(), "AI-PLAN", StringComparison.OrdinalIgnoreCase);

    public static bool IsBooking(ScheduleItemDto item) => item.IsConfirmedReservation
        || item.Flexibility == ItineraryFlexibility.ConfirmedReservation
        || item.Type is ReservationType.Lodging or ReservationType.Flight || HasCode(item);

    public static IEnumerable<(string Heading, IEnumerable<ScheduleItemDto> Items)> Groups(
        TripScheduleDto schedule, DateTimeOffset instant)
    {
        var today = DateOnly.FromDateTime(UpcomingActivitySelector.GetTripNow(schedule.TimeZoneId, instant));
        var bookings = schedule.Items.Where(IsBooking).DistinctBy(item => item.Id)
            .OrderBy(item => item.Date).ThenBy(item => item.StartsAt).ThenBy(item => item.SortOrder).ToArray();
        yield return ("BookingToday", bookings.Where(item => item.Date <= today && (item.EndsOn ?? item.Date) >= today));
        yield return ("BookingNext", bookings.Where(item => item.Date > today));
        yield return ("BookingPast", bookings.Where(item => (item.EndsOn ?? item.Date) < today).Reverse());
    }

    public static ExpenseActivityDto Expense(ScheduleItemDto item) =>
        new(item.Id, item.Title, item.Date, item.Type switch
        {
            ReservationType.Lodging => ExpenseCategory.Accommodation,
            ReservationType.Flight => ExpenseCategory.Flights,
            _ => ExpenseCategory.Other
        });
}
