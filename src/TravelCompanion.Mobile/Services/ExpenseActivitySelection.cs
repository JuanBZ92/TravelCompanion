using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public static class ExpenseActivitySelection
{
    // Free expenses are local-only. Their book never receives the API's activity projection.
    public static IReadOnlyList<ExpenseActivityDto> Sources(Guid tripId, TripScheduleDto? schedule,
        IReadOnlyList<ExpenseActivityDto>? synced, bool localOnly)
    {
        if (schedule?.TripId != tripId) return localOnly ? [] : synced ?? [];
        var local = schedule.Items.Select(ReservationPresentation.Expense);
        return localOnly ? local.ToArray() : local.Concat(synced ?? []).DistinctBy(x => x.Id).ToArray();
    }

    public static ExpenseActivityDto[] ForTrip(IEnumerable<ExpenseActivityDto> items, string? search = null) =>
        items.Where(x => string.IsNullOrWhiteSpace(search) || x.Title.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(x => x.Date).ThenBy(x => x.Title).ToArray();
}
