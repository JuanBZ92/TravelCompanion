using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Shared;

public static class ItineraryRoutePolicy
{
    public static bool HasCoordinatesOrPlace(ScheduleItemDto item) =>
        !string.IsNullOrWhiteSpace(item.ProviderPlaceId)
        || item.Latitude is >= -90 and <= 90 && item.Longitude is >= -180 and <= 180;

    // Same stops and order as DayAgenda. A missing location does not erase a stop
    // or make a different activity the origin of this leg.
    public static ScheduleItemDto? PreviousForMap(IEnumerable<ScheduleItemDto> items, ScheduleItemDto destination) =>
        items.Where(item => item.Id != destination.Id && (item.Date == destination.Date
                || item.Type != ReservationType.Lodging && item.Date < destination.Date && item.EndsOn >= destination.Date))
            .DistinctBy(item => item.Id)
            .Append(destination)
            .OrderBy(item => item.Date).ThenBy(item => item.StartsAt).ThenBy(item => item.SortOrder).ThenBy(item => item.Id)
            .TakeWhile(item => item.Id != destination.Id)
            .LastOrDefault();

    public static bool TryBounds(ScheduleItemDto item, string tripZoneId,
        out DateTimeOffset start, out DateTimeOffset end)
    {
        start = end = default;
        if (!item.HasExactTime) return false;
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(item.TimeZoneId ?? tripZoneId);
            var localStart = item.Date.ToDateTime(item.StartsAt, DateTimeKind.Unspecified);
            var localEnd = TravelTimeWindowPolicy.CommitmentEnd(item.Type, item.Date, item.StartsAt,
                item.EndsOn, item.EndsAt, item.DurationMinutes);
            // Ambiguous wall times cannot support a reliable departure estimate.
            if (zone.IsInvalidTime(localStart) || zone.IsAmbiguousTime(localStart)
                || zone.IsInvalidTime(localEnd) || zone.IsAmbiguousTime(localEnd)) return false;
            start = new(TimeZoneInfo.ConvertTimeToUtc(localStart, zone));
            end = new(TimeZoneInfo.ConvertTimeToUtc(localEnd, zone));
            return end >= start;
        }
        catch (TimeZoneNotFoundException) { return false; }
        catch (InvalidTimeZoneException) { return false; }
        catch (ArgumentException) { return false; }
    }

    public static ScheduleItemDto? Previous(IEnumerable<ScheduleItemDto> items,
        ScheduleItemDto destination, string tripZoneId)
    {
        if (!TryBounds(destination, tripZoneId, out var target, out _)) return null;
        return items.Where(item => item.Id != destination.Id && item.Type != ReservationType.Lodging)
            .Select(item => (Item: item, Valid: TryBounds(item, tripZoneId, out var start, out var end), Start: start, End: end))
            .Where(value => value.Valid && value.Start < target && value.End <= target && value.Start >= target.AddHours(-24))
            .OrderByDescending(value => value.Start).ThenBy(value => value.Item.Id)
            .Select(value => value.Item).FirstOrDefault();
    }
}
