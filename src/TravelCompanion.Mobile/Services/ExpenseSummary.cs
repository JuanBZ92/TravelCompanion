using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

internal sealed record ExpenseSummary(
    IReadOnlyList<LocalExpense> Rows,
    IReadOnlyList<DateOnly> Dates,
    decimal Total, int PendingConversions,
    decimal TripTotal, int PendingTripConversions,
    ExpenseBreakdownDto? Breakdown)
{
    public static ExpenseBook Effective(ExpenseBook book) =>
        book.PendingSettings is { } pending && !book.SettingsConflict
            ? book with { Settings = book.Settings with { Currency = pending.Currency, Budget = pending.Budget } }
            : book;

    // Same-currency spending needs no quote, including while a settings update is offline.
    // Keep the original values in the book so a rejected currency change can roll back.
    internal static ExpenseDto InCurrency(ExpenseDto value, string currency) =>
        value.Currency != currency || value.Deleted || value.BaseCurrency == currency && value.Rate == 1m
            ? value
            : value with { BaseCurrency = currency, Rate = 1m, RateSource = "identity", RateDate = value.Date };

    public static ExpenseSummary Build(ExpenseBook book, Guid tripId, DateOnly? date, bool showBreakdown)
    {
        var currency = Effective(book).Settings.Currency;
        // A deletion awaiting conflict resolution must remain reachable, but never counts as spending.
        var all = book.Items.Where(x => x.Value.TripId == tripId && (!x.Value.Deleted || x.Conflict))
            .OrderByDescending(x => x.Value.Date).ToArray();
        var rows = date.HasValue ? all.Where(x => x.Value.Date == date).ToArray() : all;
        var dates = all.Select(x => x.Value.Date).Distinct().Order().ToArray();
        var values = all.Select(x => InCurrency(x.Value, currency)).ToArray();
        var selectedValues = date.HasValue ? values.Where(x => x.Date == date).ToArray() : values;
        (decimal Total, int Pending) Sum(ExpenseDto[] source) => (
            ExpensePolicy.Total(source.Where(x => x.BaseCurrency == currency)),
            source.Count(x => !x.Deleted && (x.Rate is null || x.BaseCurrency != currency)));
        var trip = Sum(values);
        var selected = date.HasValue ? Sum(selectedValues) : trip;
        return new(rows, dates, selected.Total, selected.Pending, trip.Total, trip.Pending,
            showBreakdown ? ExpensePolicy.Breakdown(selectedValues, currency) : null);
    }

    public static DateOnly EditorDate(ExpenseDto? original, ExpenseActivityDto? activity, DateOnly? selected, DateOnly today) =>
        original?.Date ?? activity?.Date ?? selected ?? today;
}
