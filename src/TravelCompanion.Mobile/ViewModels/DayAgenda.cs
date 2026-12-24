using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed record DayGap(string Period, DateTime Start, DateTime End)
{
    public string Label => string.Format(LocalizationResourceManager.Instance["RevAgendaGap"],
        TripDayOverview.PeriodLabel(Period));
    public string Range => $"{Start:HH:mm} – {End:HH:mm}";
}

public sealed record AgendaRow(DayStop? Stop, DayGap? Gap, DateTime Start)
{
    public ScheduleItemDto? Item => Stop?.Item;
    public string Title => Item?.Title ?? Gap?.Label ?? "";
    public string Time => Item is { } item ? TripDayOverview.PlanTimeLabel(item, DateOnly.FromDateTime(Start)) : "";
    public string Number => Stop?.Number.ToString() ?? "";
    public bool IsStop => Stop != null;
    public bool IsGap => Gap != null;
    public bool IsNext => Stop?.IsNext == true;
    public bool IsPast => Stop?.IsPast == true;
    public bool ShowNumber => IsStop && !IsPast;
    public string Notes => Item is { } item ? ItineraryNotePreview.Resolve(item.Notes, item.CuratedNotes) : "";
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);
    public string Confirmation => Item is { } item && ReservationPresentation.HasCode(item) ? item.ConfirmationCode
        : Item?.PlanningKind == ScheduleItemKind.TravelerReservation ? LocalizationResourceManager.Instance["BookingConfirmed"] : "";
    public bool HasConfirmation => Confirmation.Length > 0;
    public bool ShowDirections => IsNext && Stop?.HasDestination == true;
    public bool CanUndo { get; init; }
    public string Options => string.Format(LocalizationResourceManager.Instance["RevAgendaOptions"], Title);
}

internal static class DayAgenda
{
    private static readonly (string Key, int Start, int End)[] Periods =
        [("morning", 8, 12), ("midday", 12, 15), ("afternoon", 15, 20), ("night", 20, 23)];

    public static IReadOnlyList<AgendaRow> Build(TripScheduleDto schedule, DateOnly date, DateTimeOffset instant)
    {
        if (date < schedule.StartsOn || date > schedule.EndsOn) return [];
        var now = UpcomingActivitySelector.GetTripNow(schedule.TimeZoneId, instant);
        var today = DateOnly.FromDateTime(now);
        var stops = TripDayOverview.DayPlans(schedule, date)
            .OrderBy(item => item.Date).ThenBy(item => item.StartsAt).ThenBy(item => item.SortOrder)
            .ThenBy(item => item.Id).ToArray();
        var next = UpcomingActivitySelector.Select(stops, date, schedule.TimeZoneId, instant);
        var rows = new List<AgendaRow>();
        foreach (var item in stops)
        {
            var past = item.HasExactTime
                ? TravelTimeWindowPolicy.CommitmentEnd(item.Type, item.Date, item.StartsAt, item.EndsOn,
                    item.EndsAt, item.DurationMinutes) < now : item.Date < today;
            var stop = new DayStop(rows.Count + 1, item, past, item.Id == next?.Id && !past);
            rows.Add(new(stop, null, item.Date < date ? date.ToDateTime(TimeOnly.MinValue) : date.ToDateTime(item.StartsAt)));
        }
        foreach (var gap in Gaps(schedule, date, instant))
            rows.Add(new(null, gap, gap.Start));
        return rows.OrderBy(r => r.Start).ToArray();
    }

    // Subtract entire appointments, including those which began before the period.
    // Flexible plans with no time keep their period, without suggesting a precise gap in it.
    internal static IEnumerable<DayGap> Gaps(TripScheduleDto schedule, DateOnly date, DateTimeOffset instant,
        int minimumMinutes = 45)
    {
        if (date < schedule.StartsOn || date > schedule.EndsOn || minimumMinutes < 1 ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(schedule.TimeZoneId, out var zone)) yield break;
        var now = TimeZoneInfo.ConvertTime(instant, zone).DateTime;
        if (date < DateOnly.FromDateTime(now)) yield break;
        var busy = new List<TravelFixedCommitment>();
        foreach (var item in schedule.Items.Where(i => i.HasExactTime))
        {
            var end = TravelTimeWindowPolicy.CommitmentEnd(item.Type, item.Date, item.StartsAt,
                item.EndsOn, item.EndsAt, item.DurationMinutes);
            if (!TravelTimeWindowPolicy.TryConvertToTripTime(item.Date.ToDateTime(item.StartsAt), item.TimeZoneId,
                    zone, out var from) || !TravelTimeWindowPolicy.TryConvertToTripTime(end, item.TimeZoneId, zone, out var to))
                yield break;
            if (from < date.ToDateTime(TimeOnly.MaxValue) && to > date.ToDateTime(TimeOnly.MinValue)) busy.Add(new(from, to));
        }
        busy.Sort((a,b) => a.StartsAtLocal.CompareTo(b.StartsAtLocal));
        foreach (var period in Periods)
        {
            if (schedule.Items.Any(i => i.Date == date && !i.HasExactTime && i.EffectivePeriodKey == period.Key)) continue;
            var cursor = date.ToDateTime(new TimeOnly(period.Start, 0));
            var limit = date.ToDateTime(new TimeOnly(period.End, 0));
            foreach (var range in busy)
            {
                if (range.EndsAtLocal <= cursor) continue;
                if (range.StartsAtLocal >= limit) break;
                if (TravelTimeWindowPolicy.Resolve(date, cursor, range.StartsAtLocal, [], now) is { } window
                    && window.AvailableMinutes >= minimumMinutes)
                    yield return new(period.Key, window.StartsAtLocal, window.EndsAtLocal);
                cursor = range.EndsAtLocal;
                if (cursor >= limit) break;
            }
            if (TravelTimeWindowPolicy.Resolve(date, cursor, limit, [], now) is { } tail
                && tail.AvailableMinutes >= minimumMinutes)
                yield return new(period.Key, tail.StartsAtLocal, tail.EndsAtLocal);
        }
    }
}
