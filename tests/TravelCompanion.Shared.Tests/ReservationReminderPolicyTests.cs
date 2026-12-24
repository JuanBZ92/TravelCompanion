using TravelCompanion.Shared;

namespace TravelCompanion.Shared.Tests;

public sealed class ReservationReminderPolicyTests
{
    [Fact]
    public void Tokyo_reservation_has_same_instant_in_Barcelona_and_Japan()
    {
        var now = new DateTimeOffset(2026, 9, 21, 9, 30, 0, TimeSpan.Zero);
        var due = ReservationReminderPolicy.ChooseTime(new(2026, 9, 21), new(20, 1), "Asia/Tokyo", now);
        var reminder = ReservationReminderPolicy.Describe(Guid.NewGuid(), ReservationType.Event,
            new(2026, 9, 21), new(20, 1), "Asia/Tokyo", "Test", due, true)!;
        Assert.Equal(now.AddMinutes(1), reminder.NotifyAtUtc);
        var barcelona = TimeZoneInfo.ConvertTime(reminder.NotifyAtUtc, TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid"));
        var tokyo = TimeZoneInfo.ConvertTime(reminder.NotifyAtUtc, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo"));
        Assert.Equal(11, barcelona.Hour);
        Assert.Equal(31, barcelona.Minute);
        Assert.Equal(18, tokyo.Hour);
        Assert.Equal(barcelona.UtcDateTime, tokyo.UtcDateTime);
    }

    [Theory]
    [InlineData(ItineraryFlexibility.Flexible)]
    [InlineData(ItineraryFlexibility.FixedByTraveler)]
    [InlineData(ItineraryFlexibility.ConfirmedReservation)]
    public void Only_exact_reservations_trigger_an_automatic_reminder(ItineraryFlexibility flexibility)
    {
        Assert.True(ReservationReminderPolicy.IsEligible(ReservationType.Event, ItineraryTimePrecision.Exact,
            ScheduleItemKind.TravelerReservation, flexibility));
        Assert.False(ReservationReminderPolicy.IsEligible(ReservationType.Event, ItineraryTimePrecision.PeriodOnly,
            ScheduleItemKind.ConfirmedReservation, flexibility));
    }

    [Fact]
    public void City_change_notifies_previous_day_at_nine_local_once_and_disappears_if_removed()
    {
        var id = Guid.NewGuid();
        (Guid Id, DateOnly Date, string City)[] days =
        [
            (Guid.NewGuid(), new(2026, 10, 5), " Tokyo "),
            (Guid.NewGuid(), new(2026, 10, 6), "tokyo"),
            (id, new(2026, 10, 7), "Kyoto")
        ];
        var now = DateTimeOffset.Parse("2026-10-01T00:00:00Z");
        var reminder = Assert.Single(ReservationReminderPolicy.CityChanges(days.Reverse(), "Asia/Tokyo", now, false));
        Assert.Equal(DateTimeOffset.Parse("2026-10-06T00:00:00Z"), reminder.NotifyAtUtc);
        Assert.Null(reminder.ReservationId);
        Assert.Equal(id, reminder.TripDayId);
        Assert.Contains("Kyoto", reminder.Body);
        Assert.Empty(ReservationReminderPolicy.CityChanges(days.Take(2), "Asia/Tokyo", now, false));
        Assert.Empty(ReservationReminderPolicy.CityChanges(days, "Asia/Tokyo", reminder.NotifyAtUtc, false));
    }

    [Theory]
    [InlineData(ReservationType.Event, "Reserva")]
    [InlineData(ReservationType.Flight, "Vuelo")]
    [InlineData(ReservationType.Lodging, "Check-in")]
    public void Tokyo_reservations_use_one_localized_deadline(ReservationType type, string label)
    {
        var due = ReservationReminderPolicy.ChooseTime(new(2026, 10, 6), new(19, 0), "Asia/Tokyo",
            new DateTimeOffset(2026, 10, 6, 0, 0, 0, TimeSpan.Zero));
        var reminder = ReservationReminderPolicy.Describe(Guid.NewGuid(), type, new(2026, 10, 6), new(19, 0),
            "Asia/Tokyo", "Test", due, false)!;
        Assert.Equal(new DateTimeOffset(2026, 10, 6, 8, 30, 0, TimeSpan.Zero), reminder.NotifyAtUtc);
        Assert.StartsWith(label, reminder.Title);
        Assert.Contains("90 minutos", reminder.Body);
    }

    [Theory]
    [InlineData(180, 90)]
    [InlineData(90, 90)]
    [InlineData(89, 30)]
    [InlineData(60, 30)]
    [InlineData(30, 30)]
    [InlineData(29, null)]
    [InlineData(15, null)]
    [InlineData(0, null)]
    [InlineData(-5, null)]
    public void Choose_once_including_exact_thresholds(int remaining, int? lead)
    {
        var start = DateTimeOffset.Parse("2026-10-06T20:00:00Z");
        var due = ReservationReminderPolicy.ChooseTime(new(2026, 10, 6), new(20, 0), "UTC", start.AddMinutes(-remaining));
        Assert.Equal(lead.HasValue ? start.AddMinutes(-lead.Value) : null, due);
    }

    [Fact]
    public void Late_check_in_has_one_previous_day_reminder_and_stable_identity_when_edited()
    {
        var id = Guid.NewGuid();
        var due = ReservationReminderPolicy.ChooseTime(new(2026, 10, 6), new(0, 15), "UTC",
            DateTimeOffset.Parse("2026-10-05T23:15:00Z"));
        var first = ReservationReminderPolicy.Describe(id, ReservationType.Lodging, new(2026, 10, 6), new(0, 15),
            "UTC", "Hotel", due, true)!;
        Assert.Equal(DateTimeOffset.Parse("2026-10-05T23:45:00Z"), first.NotifyAtUtc);
        Assert.Contains("30 minutes", first.Body);
        Assert.Null(ReservationReminderPolicy.Describe(id, ReservationType.Lodging, new(2026, 10, 6), new(2, 15),
            "UTC", "Hotel", due, true));
        var edited = ReservationReminderPolicy.Describe(id, ReservationType.Lodging, new(2026, 10, 6), new(2, 15),
            "UTC", "Hotel", due!.Value.AddHours(1), true)!;
        Assert.Equal(first.Id, edited.Id);
        Assert.Contains("90 minutes", edited.Body);
    }

    [Theory]
    [InlineData(ReservationType.Event)]
    [InlineData(ReservationType.Flight)]
    [InlineData(ReservationType.Lodging)]
    public void Period_only_never_schedules_reminders(ReservationType type) => Assert.False(
        ReservationReminderPolicy.IsEligible(type, ItineraryTimePrecision.PeriodOnly,
            ScheduleItemKind.ConfirmedReservation, ItineraryFlexibility.ConfirmedReservation));

    [Fact]
    public void Flexible_and_fixed_activities_are_not_confirmed_reservations()
    {
        Assert.False(ReservationReminderPolicy.IsEligible(ReservationType.Event, ItineraryTimePrecision.Exact,
            ScheduleItemKind.Recommendation, ItineraryFlexibility.Flexible));
        Assert.False(ReservationReminderPolicy.IsEligible(ReservationType.Event, ItineraryTimePrecision.Exact,
            ScheduleItemKind.ManualEvent, ItineraryFlexibility.FixedByTraveler));
        Assert.True(ReservationReminderPolicy.IsEligible(ReservationType.Event, ItineraryTimePrecision.Exact,
            ScheduleItemKind.ManualEvent, ItineraryFlexibility.ConfirmedReservation));
    }

    [Theory]
    [InlineData("Not/AZone", 10, 6, 19)]
    [InlineData("Europe/Madrid", 3, 29, 2)]
    [InlineData("Europe/Madrid", 10, 25, 2)]
    public void Unknown_or_ambiguous_times_are_not_guessed(string zone, int month, int day, int hour) => Assert.Null(
        ReservationReminderPolicy.ChooseTime(new(2026, month, day), new(hour, 30),
            zone, DateTimeOffset.Parse("2026-01-01T00:00:00Z")));
}
