using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Controllers;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Pages.Admin;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed class ReservationReminderEndpointTests
{
    [Fact]
    public async Task Requires_authentication()
    {
        await using var db = Database();
        var controller = Controller(db);
        Assert.IsType<UnauthorizedResult>((await controller.GetReminders("es", default)).Result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_selected_owned_trip_exact_reservations_are_returned_and_deletion_removes_them(bool legacyPreference)
    {
        await using var db = Database();
        var user = new AppUser { Id = Guid.NewGuid(), Email = "reminders@test.invalid", DisplayName = "Test" };
        db.AppUsers.Add(user);
        var trip = new Trip { Id = Guid.NewGuid(), AppUserId = user.Id, TravelerName = "Test", TimeZoneId = "Asia/Tokyo" };
        var another = new Trip { Id = Guid.NewGuid(), AppUserId = user.Id, TravelerName = "Other" };
        var foreign = new Trip { Id = Guid.NewGuid(), AppUserId = Guid.NewGuid(), TravelerName = "Foreign" };
        db.Trips.AddRange(trip, another, foreign);
        var reservation = Item(trip.Id);
        reservation.ReminderEnabled = legacyPreference;
        var ordinary = Item(trip.Id);
        ordinary.PlanningKind = ScheduleItemKind.ManualEvent;
        ordinary.ReminderEnabled = true;
        db.Reservations.Add(ordinary);
        var flexible = Item(trip.Id); flexible.TimePrecision = ItineraryTimePrecision.PeriodOnly;
        db.Reservations.AddRange(reservation, flexible, Item(another.Id), Item(foreign.Id));
        await db.SaveChangesAsync();
        var sessions = new UserSessionService(db);
        var (_, token) = await sessions.CreateSessionAsync(user, tripId: trip.Id, accessMode: SessionAccessMode.FreeMapPreview);
        var controller = Controller(db, token);
        var reminders = Assert.IsAssignableFrom<IReadOnlyList<ReservationReminderDto>>(
            Assert.IsType<OkObjectResult>((await controller.GetReminders("es", default)).Result).Value);
        Assert.Equal(reservation.Id, Assert.Single(reminders).ReservationId);
        Assert.False(ordinary.ReminderEnabled);
        db.Reservations.Remove(reservation);
        await db.SaveChangesAsync();
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<ReservationReminderDto>>(
            Assert.IsType<OkObjectResult>((await controller.GetReminders("es", default)).Result).Value));
        trip.IsArchived = false;
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3));
        var change = new TripDayPlan { Id = Guid.NewGuid(), TripId = trip.Id, Date = date.AddDays(1), City = "Kyoto" };
        db.TripDayPlans.AddRange(new TripDayPlan { Id = Guid.NewGuid(), TripId = trip.Id, Date = date, City = "Tokyo" }, change);
        await db.SaveChangesAsync();
        var withCityChange = Assert.IsAssignableFrom<IReadOnlyList<ReservationReminderDto>>(
            Assert.IsType<OkObjectResult>((await controller.GetReminders("es", default)).Result).Value);
        Assert.Equal(change.Id, Assert.Single(withCityChange, item => item.ReservationId is null).TripDayId);
        trip.IsArchived = true;
        db.Reservations.Add(Item(trip.Id));
        await db.SaveChangesAsync();
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<ReservationReminderDto>>(
            Assert.IsType<OkObjectResult>((await controller.GetReminders("es", default)).Result).Value));
    }

    [Fact]
    public async Task Reopening_and_editing_notes_after_a_90_minute_notice_never_creates_a_second_deadline()
    {
        await using var db = Database();
        var user = new AppUser { Id = Guid.NewGuid(), Email = "reminders@test.invalid", DisplayName = "Test" };
        var trip = new Trip { Id = Guid.NewGuid(), AppUser = user, TravelerName = "Test", TimeZoneId = "UTC" };
        db.Trips.Add(trip);
        var start = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60 * 60).AddHours(1);
        var item = Item(trip.Id);
        item.Date = DateOnly.FromDateTime(start.UtcDateTime);
        item.StartsAt = TimeOnly.FromDateTime(start.UtcDateTime);
        item.ReminderAtUtc = start.AddMinutes(-90);
        db.Reservations.Add(item);
        await db.SaveChangesAsync();
        var sessions = new UserSessionService(db);
        var (_, token) = await sessions.CreateSessionAsync(user, tripId: trip.Id, accessMode: SessionAccessMode.FreeMapPreview);
        var controller = Controller(db, token);
        db.ChangeTracker.Clear();
        var reopened = await db.Reservations.SingleAsync();
        reopened.Notes = "New note";
        await db.SaveChangesAsync();
        Assert.Equal(start.AddMinutes(-90), reopened.ReminderAtUtc);
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<ReservationReminderDto>>(
            Assert.IsType<OkObjectResult>((await controller.GetReminders("en", default)).Result).Value));
    }

    [Fact]
    public async Task Admin_trip_zone_change_reschedules_only_inherited_reminders_without_loading_the_agenda()
    {
        await using var db = Database();
        var user = new AppUser { Id = Guid.NewGuid(), Email = "zone@example.invalid", DisplayName = "Test" };
        var trip = new Trip
        {
            Id = Guid.NewGuid(), AppUserId = user.Id, DestinationId = Guid.NewGuid(),
            TravelerName = user.DisplayName, TimeZoneId = "UTC",
            StartsOn = DateOnly.FromDateTime(DateTime.UtcNow), EndsOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(4))
        };
        var inherited = Item(trip.Id);
        var fixedZone = Item(trip.Id);
        fixedZone.TimeZoneId = "UTC";
        var noTime = Item(trip.Id);
        noTime.TimePrecision = ItineraryTimePrecision.PeriodOnly;
        db.AddRange(user, trip, inherited, fixedZone, noTime);
        await db.SaveChangesAsync();
        var initial = new DateTimeOffset(inherited.Date.ToDateTime(new(17, 30)), TimeSpan.Zero);
        Assert.Equal(initial, inherited.ReminderAtUtc);
        db.ChangeTracker.Clear();

        var page = new ReservationsModel(db)
        {
            PageContext = new PageContext { HttpContext = new DefaultHttpContext() },
            TripInput = ReservationsModel.TripForm.FromEntity(trip)
        };
        page.TripInput.TimeZoneId = "Asia/Tokyo";
        await page.OnPostSaveTripAsync();
        Assert.True(page.ModelState.IsValid);
        db.ChangeTracker.Clear();
        var reminders = await db.Reservations.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.ReminderAtUtc);
        Assert.Equal(initial.AddHours(-9), reminders[inherited.Id]);
        Assert.Equal(initial, reminders[fixedZone.Id]);
        Assert.Null(reminders[noTime.Id]);

        var (_, token) = await new UserSessionService(db).CreateSessionAsync(user, tripId: trip.Id, accessMode: SessionAccessMode.FreeMapPreview);
        var scheduled = Assert.IsAssignableFrom<IReadOnlyList<ReservationReminderDto>>(
            Assert.IsType<OkObjectResult>((await Controller(db, token).GetReminders("en", default)).Result).Value);
        Assert.Equal([initial.AddHours(-9), initial], scheduled.Select(r => r.NotifyAtUtc));

        // Other writers may load the agenda with the trip and save synchronously.
        db.ChangeTracker.Clear();
        var loaded = await db.Trips.Include(t => t.Reservations).SingleAsync();
        loaded.TimeZoneId = "UTC";
        db.SaveChanges();
        Assert.Equal(initial, (await db.Reservations.AsNoTracking().SingleAsync(r => r.Id == inherited.Id)).ReminderAtUtc);
    }

    [Fact]
    public async Task Hotel_with_optional_check_in_reschedules_only_on_exact_time_changes()
    {
        await using var db = Database();
        var trip = new Trip { Id = Guid.NewGuid(), TravelerName = "Test", TimeZoneId = "Asia/Tokyo" };
        var item = Item(trip.Id);
        item.Type = ReservationType.Lodging;
        item.StartsAt = new(15, 0);
        item.TimePrecision = ItineraryTimePrecision.PeriodOnly;
        db.AddRange(trip, item);
        await db.SaveChangesAsync();
        Assert.Null(item.ReminderAtUtc);
        item.TimePrecision = ItineraryTimePrecision.Exact;
        await db.SaveChangesAsync();
        var first = new DateTimeOffset(item.Date.ToDateTime(new(4, 30)), TimeSpan.Zero);
        Assert.Equal(first, item.ReminderAtUtc);
        item.StartsAt = new(16, 0);
        await db.SaveChangesAsync();
        Assert.Equal(first.AddHours(1), item.ReminderAtUtc);
        item.TimePrecision = ItineraryTimePrecision.PeriodOnly;
        await db.SaveChangesAsync();
        Assert.Null(item.ReminderAtUtc);
    }

    private static Reservation Item(Guid trip) => new()
    {
        Id = Guid.NewGuid(), TripId = trip, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2)), StartsAt = new(19, 0),
        Title = "Reservation", City = "Tokyo", LocationName = "Place", Address = "", ConfirmationCode = "", Notes = "",
        PlanningKind = ScheduleItemKind.ConfirmedReservation
    };
    private static TravelCompanionDbContext Database() => new(new DbContextOptionsBuilder<TravelCompanionDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static NotificationsController Controller(TravelCompanionDbContext db, string? token = null)
    {
        var context = new DefaultHttpContext();
        if (token is not null) context.Request.Headers.Authorization = $"Bearer {token}";
        return new NotificationsController(db, new UserSessionService(db)) { ControllerContext = new() { HttpContext = context } };
    }
}
