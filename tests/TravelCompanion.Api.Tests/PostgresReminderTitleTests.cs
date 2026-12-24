using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Api.Models;
using TravelCompanion.Notifications.Worker.Options;
using TravelCompanion.Notifications.Worker.Services;
using TravelCompanion.Shared;

namespace TravelCompanion.Api.Tests;

public sealed class PostgresReminderTitleTests
{
    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Mixed_reminder_batch_preserves_graphemes_and_reservations_and_is_safe_to_retry()
    {
        const string upcoming = "Vuelo: ";
        const int limit = 160;
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60 * 60);
        var start = now.AddHours(28);
        var date = DateOnly.FromDateTime(start.UtcDateTime);
        var trip = new Trip
        {
            Id = Guid.NewGuid(), TravelerName = "Traveler", StartsOn = date, EndsOn = date, TimeZoneId = "UTC",
            AppUser = new AppUser { Id = Guid.NewGuid(), Email = "reminders@example.test", DisplayName = "Traveler" },
            Destination = new Destination
            {
                Id = Guid.NewGuid(), Name = "Tokyo", Slug = "tokyo", Country = "Japan",
                HeroImageUrl = "", ShortDescription = ""
            }
        };
        // Never split graphemes at the notification title length limit.
        var beforeEmoji = new string('b', limit - upcoming.Length - 1);
        var beforeAccent = new string('c', limit - upcoming.Length - 1);
        var titles = new Dictionary<Guid, string>
        {
            [Guid.NewGuid()] = "Vuelo",
            [Guid.NewGuid()] = new string('a', limit),
            [Guid.NewGuid()] = beforeEmoji + "\U0001F469\u200D\u2708\uFE0F fin",
            [Guid.NewGuid()] = beforeAccent + "e\u0301 fin"
        };
        foreach (var (id, title) in titles)
        {
            trip.Reservations.Add(new Reservation
            {
                Id = id, Title = title, Type = ReservationType.Flight, Date = date,
                StartsAt = TimeOnly.FromDateTime(start.UtcDateTime), City = "Tokyo",
                LocationName = "Airport", Address = "", ConfirmationCode = "", Notes = ""
            });
        }

        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using (var seed = database.Open())
        {
            seed.Trips.Add(trip);
            await seed.SaveChangesAsync();
        }

        async Task<int> EnqueueAsync()
        {
            await using var db = database.Open();
            var options = Microsoft.Extensions.Options.Options.Create(new NotificationWorkerOptions
            {
                LookAheadHours = 48
            });
            var scheduler = new TravelNotificationScheduler(db, options, new NoDeliverySender(),
                NullLogger<TravelNotificationScheduler>.Instance);
            return await scheduler.EnqueueUpcomingScheduleRemindersAsync(now, CancellationToken.None);
        }

        Assert.Equal(titles.Count, await EnqueueAsync());
        Assert.Equal(0, await EnqueueAsync());
        await using var read = database.Open();
        var originals = await read.Reservations.ToDictionaryAsync(row => row.Id, row => row.Title);
        var outbox = await read.NotificationOutboxItems.ToListAsync();
        Assert.Equal(titles.Count, outbox.Count);
        foreach (var (id, title) in titles)
        {
            Assert.Equal(title, originals[id]);
            var soon = Assert.Single(outbox, item => item.ReservationId == id && item.ScheduledForUtc == start.AddMinutes(-90));
            var soonText = title.StartsWith(beforeAccent, StringComparison.Ordinal) ? beforeAccent :
                title.StartsWith(beforeEmoji, StringComparison.Ordinal) ? beforeEmoji : title;
            Assert.Equal(upcoming + soonText[..Math.Min(soonText.Length, limit - upcoming.Length)], soon.Title);
        }

        // A trip-only update must persist revised deadlines for inherited zones in PostgreSQL.
        await using var edit = database.Open();
        (await edit.Trips.SingleAsync(row => row.Id == trip.Id)).TimeZoneId = "Asia/Tokyo";
        await edit.SaveChangesAsync();
        Assert.Equal(titles.Count, await EnqueueAsync());
        Assert.Equal(0, await EnqueueAsync());
        var tokyoDue = start.AddHours(-9).AddMinutes(-90);
        Assert.Equal(titles.Count, await read.NotificationOutboxItems.CountAsync(row => row.ScheduledForUtc == tokyoDue));
    }

    private sealed class NoDeliverySender : INotificationSender
    {
        public Task SendAsync(NotificationOutboxItem notification, IReadOnlyList<NotificationDeviceRegistration> devices,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Enqueue must not send notifications.");
    }
}
