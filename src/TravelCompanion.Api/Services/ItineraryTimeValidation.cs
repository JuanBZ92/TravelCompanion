using TravelCompanion.Api.Models;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

internal static class ItineraryTimeValidation
{
    public static bool HasOverlap(HttpContext context, Trip trip, ItineraryItemMutationRequest request,
        string timeZoneId, int? duration, Guid? editingId, bool trial)
    {
        ArgumentException InvalidTime() => new(ProductLanguage.Text(context,
            "Check the start, end and duration of this visit.",
            "Revisá el inicio, el fin y la duración de la visita."));
        var calendar = CalendarExchange.IsImportKey(request.IdempotencyKey);
        if (duration is < 1 or > 1440
            || request.DurationMinutes is < 15 && !calendar && request.TransferDestinationCity is null)
            throw InvalidTime();

        var others = trip.Reservations.Where(item => item.Id != editingId);
        if (!request.UseExactTime)
        {
            if (request.StartsAt.HasValue || request.EndsAt.HasValue) throw InvalidTime();
            var anchor = TripPlanPeriods.Find(request.PeriodKey)!.StartsAt;
            return others.Any(item => item.Date == request.Date && item.StartsAt == anchor);
        }

        if (request.StartsAt is not TimeOnly start || !TimeZoneInfo.TryFindSystemTimeZoneById(trip.TimeZoneId, out var zone))
            throw InvalidTime();
        if (request.EndsAt is TimeOnly end && !calendar
            && (duration.HasValue ? start.AddMinutes(duration.Value) != end : end <= start))
            throw InvalidTime();

        var localEnd = TravelTimeWindowPolicy.CommitmentEnd(ReservationType.Event, request.Date, start,
            null, request.EndsAt, duration);
        if (!TravelTimeWindowPolicy.TryConvertToTripTime(request.Date.ToDateTime(start), timeZoneId, zone, out var from)
            || !TravelTimeWindowPolicy.TryConvertToTripTime(localEnd, timeZoneId, zone, out var to)
            || to <= from || DateOnly.FromDateTime(from) < trip.StartsOn || DateOnly.FromDateTime(from) > trip.EndsOn
            || (duration.HasValue || request.EndsAt.HasValue) && DateOnly.FromDateTime(to.AddTicks(-1)) > trip.EndsOn)
            throw InvalidTime();
        if (trial && (!FreePlanningPolicy.CanPlanDate(trip.StartsOn, DateOnly.FromDateTime(from))
            || !FreePlanningPolicy.CanPlanDate(trip.StartsOn, DateOnly.FromDateTime(to.AddTicks(-1)))))
            throw InvalidTime();

        // Compare half-open intervals in the trip zone. Include commitments
        // starting on a different day and allow an exact arrival boundary.
        foreach (var item in others)
        {
            if (item.TimePrecision != ItineraryTimePrecision.Exact)
            {
                if (item.Date == request.Date && item.TripDayBlock?.PeriodKey == request.PeriodKey) return true;
                continue;
            }
            var existingEnd = TravelTimeWindowPolicy.CommitmentEnd(item.Type, item.Date, item.StartsAt,
                item.EndsOn, item.EndsAt, item.DurationMinutes);
            if (!TravelTimeWindowPolicy.TryConvertToTripTime(item.Date.ToDateTime(item.StartsAt), item.TimeZoneId,
                    zone, out var busyFrom)
                || !TravelTimeWindowPolicy.TryConvertToTripTime(existingEnd, item.TimeZoneId, zone, out var busyTo))
                return true;
            if (busyFrom < to && busyTo > from) return true;
        }
        return false;
    }
}
