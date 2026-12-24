using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

public class DayConfirmationAndExpenseSelectionTests
{
    private static readonly DateOnly Date = new(2026, 9, 29);
    private static ScheduleItemDto Item() => new(Guid.NewGuid(), null, ReservationType.Event, Date, new(10, 0), null, new(11, 0),
        "Museum", "Tokyo", "Museum", "", "", "", null, null, null, null, null, null);
    [Fact]
    public void ConfirmationChangesWhenDayChangesButNotWhenAnotherDayChanges()
    {
        var item = Item(); var other = Item() with { Date = Date.AddDays(1) };
        var original = DayReviewConfirmation.Fingerprint([item, other], Date);
        Assert.Equal(original, DayReviewConfirmation.Fingerprint([other with { Title = "Different" }, item], Date));
        Assert.NotEqual(original, DayReviewConfirmation.Fingerprint([item with { StartsAt = new(9, 0) }], Date));
        Assert.NotEqual(original, DayReviewConfirmation.Fingerprint([item with { PeriodKey = "afternoon" }], Date));
        Assert.NotEqual(original, DayReviewConfirmation.Fingerprint([], Date));
    }
    [Fact]
    public void ConfirmationIsScopedByAccountTripAndDate()
    {
        var user = Guid.NewGuid(); var trip = Guid.NewGuid(); var key = DayReviewConfirmation.Key(user, trip, Date);
        Assert.NotEqual(key, DayReviewConfirmation.Key(Guid.NewGuid(), trip, Date));
        Assert.NotEqual(key, DayReviewConfirmation.Key(user, Guid.NewGuid(), Date));
        Assert.NotEqual(key, DayReviewConfirmation.Key(user, trip, Date.AddDays(1)));
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Picker_reads_the_current_schedule_even_without_an_expense_sync(bool localOnly)
    {
        var before = Item() with { Date = Date.AddDays(-1) };
        var after = Item() with { Date = Date.AddDays(1), Type = ReservationType.Lodging };
        var trip = Guid.NewGuid();
        var schedule = new TripScheduleDto(trip, "", "", before.Date, after.Date, [after, before]);
        var activities = ExpenseActivitySelection.Sources(trip, schedule, null, localOnly);
        Assert.Equal([before.Id, after.Id], ExpenseActivitySelection.ForTrip(activities).Select(a => a.Id));
        Assert.Equal(ExpenseCategory.Accommodation, activities.First(x => x.Id == after.Id).Category);
        Assert.Empty(ExpenseActivitySelection.Sources(Guid.NewGuid(), schedule, null, localOnly));
        Assert.Equal(2, ExpenseActivitySelection.Sources(trip, schedule, activities, localOnly).Count);
        Assert.Empty(ExpenseActivitySelection.Sources(trip, null, activities, true));
    }

    [Fact]
    public void ActivityPickerKeepsRepeatedVisitsPastAndFutureAndSearchesAllDays()
    {
        var today = new ExpenseActivityDto(Guid.NewGuid(), "Museum", Date, ExpenseCategory.Activities);
        var tomorrow = today with { Id = Guid.NewGuid(), Date = Date.AddDays(1) };
        var yesterday = today with { Id = Guid.NewGuid(), Date = Date.AddDays(-1) };
        ExpenseActivityDto[] activities = [tomorrow, yesterday, today];
        Assert.Equal([yesterday, today, tomorrow], ExpenseActivitySelection.ForTrip(activities));
        Assert.Equal([yesterday, today, tomorrow], ExpenseActivitySelection.ForTrip(activities, " musE "));
        Assert.Empty(ExpenseActivitySelection.ForTrip(activities, "café"));
        Assert.Empty(ExpenseActivitySelection.ForTrip([]));
    }
}
