using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed record DayGap(string Period, DateTime Start, DateTime End)
{
    public bool HasPlans { get; init; }
    public string Label => HasPlans ? TripDayOverview.PeriodLabel(Period)
        : string.Format(LocalizationResourceManager.Instance["RevAgendaGap"], TripDayOverview.PeriodLabel(Period));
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
    public string? AddPeriod { get; init; }
    public bool IsAdd => AddPeriod != null;
    public string AddLabel => AddPeriod is null ? "" : LocalizationResourceManager.Instance[AddPeriod switch
    {
        "morning" => "RevAgendaAddMorning",
        "midday" => "RevAgendaAddMidday",
        "afternoon" => "RevAgendaAddAfternoon",
        _ => "RevAgendaAddNight"
    }];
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

    internal static TimeSpan PeriodStart(string key) =>
        TimeSpan.FromHours(Periods.First(period => period.Key == key).Start);

    internal static DayGap OccupiedPeriod(DateOnly date, string key)
    {
        var period = Periods.First(p => p.Key == key);
        return new(key, date.ToDateTime(new(period.Start, 0)), date.ToDateTime(new(period.End, 0))) { HasPlans = true };
    }

    internal static string PeriodAt(int hour) =>
        hour switch { < 5 => "night", < 12 => "morning", < 15 => "midday", < 20 => "afternoon", _ => "night" };

    private static TimeOnly SortTime(ScheduleItemDto item) => item.HasExactTime
        ? item.StartsAt : TimeOnly.FromTimeSpan(PeriodStart(item.EffectivePeriodKey));

    // Keep every real interval for the map and editor, but offer a single action
    // at the end of each occupied period on the timeline.
    internal static IReadOnlyList<AgendaRow> Timeline(IReadOnlyList<AgendaRow> rows, bool canEdit, DateTime now)
    {
        if (rows.Count == 0) return [];
        var date = DateOnly.FromDateTime(rows[0].Start);
        var visible = rows.Where(row => row.Gap is not { HasPlans: true }).ToList();
        if (!canEdit) return visible;
        var occupied = new HashSet<string>();
        foreach (var row in rows)
        {
            if (row.Gap is { HasPlans: true } gap) occupied.Add(gap.Period);
            if (row.Item is { } item && item.Date == date)
                occupied.Add(item.HasExactTime ? PeriodAt(item.StartsAt.Hour) : item.EffectivePeriodKey);
        }
        foreach (var period in Periods)
        {
            if (!occupied.Contains(period.Key) || visible.Any(row => row.Gap?.Period == period.Key)) continue;
            var end = date.ToDateTime(new TimeOnly(period.End, 0));
            if (end > now) visible.Add(new(null, null, period.Key == "night" ? date.ToDateTime(TimeOnly.MaxValue) : end)
                { AddPeriod = period.Key });
        }
        return visible.OrderBy(row => row.Start).ThenByDescending(row => row.IsAdd).ToArray();
    }

    internal static DayGap[] Intervals(IReadOnlyList<AgendaRow> rows, string period) =>
        rows.Select(row => row.Gap).OfType<DayGap>().Where(gap => gap.Period == period).ToArray();

    public static IReadOnlyList<AgendaRow> Build(TripScheduleDto schedule, DateOnly date, DateTimeOffset instant)
    {
        if (date < schedule.StartsOn || date > schedule.EndsOn) return [];
        var now = UpcomingActivitySelector.GetTripNow(schedule.TimeZoneId, instant);
        var today = DateOnly.FromDateTime(now);
        var stops = TripDayOverview.DayPlans(schedule, date)
            .OrderBy(item => item.Date).ThenBy(SortTime).ThenBy(item => item.SortOrder)
            .ThenBy(item => item.Id).ToArray();
        var next = UpcomingActivitySelector.Select(stops, date, schedule.TimeZoneId, instant);
        var rows = new List<AgendaRow>();
        foreach (var item in stops)
        {
            var past = item.HasExactTime
                ? TravelTimeWindowPolicy.CommitmentEnd(item.Type, item.Date, item.StartsAt, item.EndsOn,
                    item.EndsAt, item.DurationMinutes) < now : item.Date < today;
            var stop = new DayStop(rows.Count + 1, item, past, item.Id == next?.Id && !past);
            rows.Add(new(stop, null, item.Date < date ? date.ToDateTime(TimeOnly.MinValue) : date.ToDateTime(SortTime(item))));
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
            // Flexible visits count for the timeline but do not reserve a real interval.
            var flexible = schedule.Items.Any(i => i.Date == date && !i.HasExactTime && i.EffectivePeriodKey == period.Key);
            var cursor = date.ToDateTime(new TimeOnly(period.Start, 0));
            var limit = date.ToDateTime(new TimeOnly(period.End, 0));
            // A breakfast before 08:00 or a late dinner still belongs to that period.
            var hasPlans = flexible || busy.Any(range => range.StartsAtLocal < limit && range.EndsAtLocal > cursor
                || DateOnly.FromDateTime(range.StartsAtLocal) == date && PeriodAt(range.StartsAtLocal.Hour) == period.Key);
            foreach (var range in busy)
            {
                if (range.EndsAtLocal <= cursor) continue;
                if (range.StartsAtLocal >= limit) break;
                if (TravelTimeWindowPolicy.Resolve(date, cursor, range.StartsAtLocal, [], now) is { } window
                    && window.AvailableMinutes >= minimumMinutes)
                    yield return new(period.Key, window.StartsAtLocal, window.EndsAtLocal) { HasPlans = hasPlans };
                cursor = range.EndsAtLocal;
                if (cursor >= limit) break;
            }
            if (TravelTimeWindowPolicy.Resolve(date, cursor, limit, [], now) is { } tail
                && tail.AvailableMinutes >= minimumMinutes)
                yield return new(period.Key, tail.StartsAtLocal, tail.EndsAtLocal) { HasPlans = hasPlans };
        }
    }
}
