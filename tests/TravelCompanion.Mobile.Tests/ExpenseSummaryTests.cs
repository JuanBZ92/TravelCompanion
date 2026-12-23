using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class ExpenseTextTests
{
    [Fact]
    public async Task Existing_expense_controls_follow_account_language_even_in_a_previous_execution_context()
    {
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        var day = new DateOnly(2027, 1, 10);
        try
        {
            resources.SetCulture("es");
            Assert.Equal("10 enero", ExpenseText.Day(day));
            Assert.Equal("Total del día", ExpenseText.Total(true));
            Assert.Equal("Comida", ExpenseText.Category(ExpenseCategory.Food));
            Assert.Equal("+ Agregar gasto", ExpenseText.Add);
            Assert.Equal("Reintentar", ExpenseText.Retry);
            Assert.Equal("22,50 EUR", ExpenseText.Money(22.5m, "EUR"));

            await Task.Run(() => resources.SetCulture("en-US"));
            Assert.Equal("January 10", ExpenseText.Day(day));
            Assert.Equal("Day total", ExpenseText.Total(true));
            Assert.Equal("Trip total", ExpenseText.Total(false));
            Assert.Equal("Food", ExpenseText.Category(ExpenseCategory.Food));
            Assert.Equal("+ Add expense", ExpenseText.Add);
            Assert.Equal("Retry", ExpenseText.Retry);
            Assert.Equal("22.50 EUR", ExpenseText.Money(22.5m, "EUR"));
            Assert.Equal("¥ 12,340", ExpenseText.Amount(12340m, "JPY"));
            resources.SetCulture("es");
            Assert.Equal("Total del viaje", ExpenseText.Total(false));
            Assert.Equal("Transporte", ExpenseText.Category(ExpenseCategory.Transport));
        }
        finally { resources.SetCulture(previous); }
    }
}

public sealed class ExpenseSummaryTests
{
    private readonly Guid trip = Guid.NewGuid();
    private readonly DateOnly first = new(2027, 4, 3);

    [Fact]
    public void Filter_preserves_trip_budget_totals_and_other_days_while_hiding_foreign_or_deleted_rows()
    {
        var second = first.AddDays(1);
        var dinner = Entry(second, 4800, ExpenseCategory.Food);
        var book = new ExpenseBook(new("JPY", 20000, 1, Guid.NewGuid()),
        [
            Entry(first, 620, ExpenseCategory.Transport),
            dinner,
            Entry(second, 450, ExpenseCategory.Drinks),
            new(dinner.Value with { Id = Guid.NewGuid(), Deleted = true }),
            new(dinner.Value with { Id = Guid.NewGuid(), TripId = Guid.NewGuid(), Date = first.AddDays(5) })
        ]);
        var all = ExpenseSummary.Build(book, trip, null, false);
        Assert.Equal(5870m, all.Total);
        Assert.Equal(all.Total, all.TripTotal);
        Assert.Equal([first, second], all.Dates);
        Assert.Equal([second, second, first], all.Rows.Select(x => x.Value.Date));
        Assert.Null(all.Breakdown);

        var day = ExpenseSummary.Build(book, trip, second, true);
        Assert.Equal(5250m, day.Total);
        Assert.Equal(5870m, day.TripTotal);
        Assert.Equal(all.Dates, day.Dates);
        Assert.Equal(day.Total, Assert.Single(day.Breakdown!.Days).Total);
        Assert.Equal(day.Total, day.Breakdown.Categories.Sum(x => x.Total));
        Assert.Equal(2, day.Breakdown.Categories.Count);
        Assert.Equal(4800m, day.Breakdown.Categories.Single(x => x.Category == ExpenseCategory.Food).Total);

        var empty = ExpenseSummary.Build(book, trip, first.AddDays(2), false);
        Assert.Empty(empty.Rows);
        Assert.Equal(0m, empty.Total);
        Assert.Equal(5870m, empty.TripTotal);
        Assert.Equal(all.Dates, empty.Dates);
    }

    [Fact]
    public void Pending_exchange_and_conflict_do_not_fabricate_values_or_drop_the_deleted_conflict()
    {
        var coffee = Entry(first, 3.25m, ExpenseCategory.Drinks);
        var book = new ExpenseBook(new("EUR", null, 2, Guid.NewGuid()),
        [
            new(coffee.Value with { Currency = "USD", Rate = 150.0m }),
            new(coffee.Value with { Id = Guid.NewGuid(), Currency = "EUR", Rate = null }),
            new(coffee.Value with { Id = Guid.NewGuid(), Currency = "EUR", BaseCurrency = "EUR", Date = first.AddDays(1) }),
            new(coffee.Value with { Id = Guid.NewGuid(), Deleted = true }, Conflict: true)
        ], PendingSettings: new("JPY", 12000m, 2, Guid.NewGuid()));
        var day = ExpenseSummary.Build(book, trip, first, true);
        Assert.Equal(3, day.Rows.Count);
        Assert.Equal(488m, day.Total);
        Assert.Equal(1, day.PendingConversions);
        Assert.Equal(2, day.PendingTripConversions);
        var drinks = Assert.Single(day.Breakdown!.Categories);
        Assert.Equal(488m, drinks.Total);
        Assert.Equal(1, drinks.Pending);
        Assert.Equal("JPY", day.Breakdown.Currency);
        var conflict = ExpenseSummary.Build(book with { SettingsConflict = true }, trip, null, false);
        // The rejected settings restore EUR. Both EUR amounts are now known, including
        // the one whose previous conversion into yen had never completed.
        Assert.Equal(6.50m, conflict.Total);
        Assert.Equal(1, conflict.PendingConversions);
        Assert.Null(conflict.Breakdown);
    }

    [Fact]
    public void Selected_day_prefills_new_expenses_without_moving_an_existing_expense_or_reservation()
    {
        var selected = first.AddDays(1);
        var today = first.AddDays(2);
        var entry = Entry(first, 700, ExpenseCategory.Food);
        var activity = new ExpenseActivityDto(Guid.NewGuid(), "Museum", first.AddDays(3), ExpenseCategory.Activities);
        Assert.Equal(first, ExpenseSummary.EditorDate(entry.Value, activity, selected, today));
        Assert.Equal(activity.Date, ExpenseSummary.EditorDate(null, activity, selected, today));
        Assert.Equal(selected, ExpenseSummary.EditorDate(null, null, selected, today));
        Assert.Equal(today, ExpenseSummary.EditorDate(null, null, null, today));
    }

    private LocalExpense Entry(DateOnly date, decimal amount, ExpenseCategory category) =>
        new(new(Guid.NewGuid(), trip, amount, "JPY", date, category, "Synthetic", null, null,
            1m, date, "identity", "JPY", 1, false, Guid.NewGuid()));
}
