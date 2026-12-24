using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Shared;

public static class ReservationReminderPolicy
{
    public static bool IsEligible(ReservationType type, ItineraryTimePrecision precision,
        ScheduleItemKind kind, ItineraryFlexibility flexibility) => precision == ItineraryTimePrecision.Exact
        && (type is ReservationType.Flight or ReservationType.Lodging
            || kind is ScheduleItemKind.ConfirmedReservation or ScheduleItemKind.TravelerReservation
            || flexibility == ItineraryFlexibility.ConfirmedReservation);

    // Choose only at confirmation or rescheduling. Reading a booking later must not select a second deadline.
    public static DateTimeOffset? ChooseTime(DateOnly date, TimeOnly time, string timeZoneId, DateTimeOffset savedAt)
    {
        if (ResolveStart(date, time, timeZoneId) is not { } value) return null;
        var minutes = (value.Start - savedAt).TotalMinutes;
        return minutes >= 90 ? value.Start.AddMinutes(-90) : minutes >= 30 ? value.Start.AddMinutes(-30) : null;
    }

    public static ReservationReminderDto? Describe(Guid id, ReservationType type, DateOnly date, TimeOnly time,
        string timeZoneId, string title, DateTimeOffset? notifyAtUtc, bool english)
    {
        if (notifyAtUtc is not { } due || ResolveStart(date, time, timeZoneId) is not { } value) return null;
        var minutes = (value.Start - due).TotalMinutes;
        if (minutes is not (90 or 30)) return null;
        var label = type switch
        {
            ReservationType.Flight => english ? "Flight" : "Vuelo",
            ReservationType.Lodging => "Check-in",
            _ => english ? "Reservation" : "Reserva"
        };
        return new($"reservation-{id:N}", id, due, $"{label}: {title}",
            english ? $"In {minutes} minutes, at {time:HH:mm} ({value.Zone.Id})."
                    : $"En {minutes} minutos, a las {time:HH:mm} ({value.Zone.Id}).");
    }

    public static IReadOnlyList<ReservationReminderDto> CityChanges(
        IEnumerable<(Guid Id, DateOnly Date, string City)> days, string timeZoneId, DateTimeOffset now, bool english)
    {
        var ordered = days.OrderBy(day => day.Date).ToList();
        var reminders = new List<ReservationReminderDto>();
        for (var i = 1; i < ordered.Count; i++)
        {
            var previous = ordered[i - 1];
            var current = ordered[i];
            if (current.Date != previous.Date.AddDays(1) || string.IsNullOrWhiteSpace(previous.City)
                || string.IsNullOrWhiteSpace(current.City)
                || string.Equals(previous.City.Trim(), current.City.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            var resolved = ResolveStart(current.Date.AddDays(-1), new TimeOnly(9, 0), timeZoneId);
            if (resolved is not { } value || value.Start <= now) continue;
            reminders.Add(new ReservationReminderDto($"city-change-{current.Id:N}", null, value.Start,
                english ? "City change tomorrow" : "Mañana cambiás de ciudad",
                english ? $"{previous.City.Trim()} → {current.City.Trim()}. Review your transport and accommodation."
                    : $"{previous.City.Trim()} → {current.City.Trim()}. Revisá tu traslado y alojamiento.", current.Id));
        }
        return reminders;
    }

    private static (TimeZoneInfo Zone, DateTimeOffset Start)? ResolveStart(DateOnly date, TimeOnly time, string timeZoneId)
    {
        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (TimeZoneNotFoundException) { return null; }
        catch (InvalidTimeZoneException) { return null; }
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        // Never guess an invalid or ambiguous daylight-saving time.
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local)) return null;
        var start = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone));
        return (zone, start);
    }
}
