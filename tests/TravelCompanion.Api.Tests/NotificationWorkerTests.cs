using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Notifications.Worker;
using TravelCompanion.Notifications.Worker.Options;
using TravelCompanion.Notifications.Worker.Services;
using TravelCompanion.Shared;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace TravelCompanion.Api.Tests;

public sealed class NotificationWorkerTests
{
    private sealed class RecordingSender : INotificationSender
    {
        internal List<(Guid? Id, string Body)> Sent { get; } = [];
        public Task SendAsync(NotificationOutboxItem notification, IReadOnlyList<NotificationDeviceRegistration> devices,
            CancellationToken cancellationToken)
        {
            Assert.Single(devices);
            Sent.Add((notification.ReservationId, notification.Body));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Reschedule_and_cancel_skip_obsolete_outbox_rows_and_send_once_to_permitted_devices()
    {
        await using var db = new TravelCompanionDbContext(new DbContextOptionsBuilder<TravelCompanionDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var user = new AppUser { Id = Guid.NewGuid(), Email = "notify@example.invalid", DisplayName = "Test" };
        var trip = new Trip { Id = Guid.NewGuid(), TravelerName = "Test", AppUser = user, TimeZoneId = "UTC" };
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60 * 60);
        var start = now.AddHours(3);
        Reservation Booking() => new()
        {
            Id = Guid.NewGuid(), TripId = trip.Id, Type = ReservationType.Lodging,
            Date = DateOnly.FromDateTime(start.UtcDateTime), StartsAt = TimeOnly.FromDateTime(start.UtcDateTime),
            Title = "Stay", City = "Tokyo", LocationName = "Hotel", Address = "", ConfirmationCode = "", Notes = ""
        };
        var same = Booking();
        var moved = Booking();
        var canceled = Booking();
        var late = Booking();
        late.Date = DateOnly.FromDateTime(now.AddHours(1).UtcDateTime);
        late.StartsAt = TimeOnly.FromDateTime(now.AddHours(1).UtcDateTime);
        db.AddRange(trip, same, moved, canceled, late);
        foreach (var allowed in new[] { true, false })
            db.NotificationDeviceRegistrations.Add(new()
            {
                Id = Guid.NewGuid(), UserId = user.Id, InstallationId = Guid.NewGuid().ToString(),
                Platform = "android", PushToken = "synthetic", ScheduleRemindersEnabled = allowed, Locale = "en-US"
            });
        await db.SaveChangesAsync();
        var sender = new RecordingSender();
        var scheduler = new TravelNotificationScheduler(db, OptionsFactory.Create(new NotificationWorkerOptions()),
            sender, NullLogger<TravelNotificationScheduler>.Instance);
        Assert.Equal(now.AddMinutes(30), late.ReminderAtUtc);
        Assert.Equal(4, await scheduler.EnqueueUpcomingScheduleRemindersAsync(now, default));
        Assert.Equal(0, await scheduler.EnqueueUpcomingScheduleRemindersAsync(now, default));
        same.Notes = "Edit";
        moved.Date = moved.Date.AddDays(1);
        canceled.TimePrecision = ItineraryTimePrecision.PeriodOnly;
        await db.SaveChangesAsync();
        Assert.Equal(1, await scheduler.EnqueueUpcomingScheduleRemindersAsync(now, default));
        Assert.Equal(1, await scheduler.DispatchDueNotificationsAsync(now.AddHours(1), default));
        Assert.Empty(sender.Sent);
        Assert.Equal(3, await scheduler.DispatchDueNotificationsAsync(start.AddMinutes(-90), default));
        Assert.Equal(same.Id, Assert.Single(sender.Sent).Id);
        Assert.Contains("90 minutes", sender.Sent[0].Body);
        Assert.Equal(0, await scheduler.DispatchDueNotificationsAsync(start.AddMinutes(-30), default));
        Assert.Equal(1, await scheduler.DispatchDueNotificationsAsync(start.AddDays(1).AddMinutes(-90), default));
        Assert.Equal(moved.Id, sender.Sent[1].Id);
        Assert.Equal(2, sender.Sent.Count);
    }

    [Fact]
    public async Task Cancelled_tick_does_not_open_a_scope_or_dispatch()
    {
        var errors = new CapturedLog<NotificationWorker>();
        await using var empty = new ServiceCollection().BuildServiceProvider();
        using var worker = new NotificationWorker(empty.GetRequiredService<IServiceScopeFactory>(),
            OptionsFactory.Create(new NotificationWorkerOptions()), errors);
        await worker.RunOnceAsync(new CancellationToken(canceled: true));
        Assert.Empty(errors.Output);
    }

    [Fact]
    public async Task Cancellation_during_enqueue_does_not_start_dispatch()
    {
        using var stop = new CancellationTokenSource();
        var scopes = 0;
        var errors = new CapturedLog<NotificationWorker>();
        await using var provider = new ServiceCollection()
            .AddScoped<TravelNotificationScheduler>(_ =>
            {
                scopes++;
                stop.Cancel();
                throw new OperationCanceledException(stop.Token);
            }).BuildServiceProvider();
        using var worker = new NotificationWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            OptionsFactory.Create(new NotificationWorkerOptions()), errors);
        await worker.RunOnceAsync(stop.Token);
        Assert.Equal(1, scopes);
        Assert.Empty(errors.Output);
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_pending_notification_is_dispatched_even_if_enqueue_fails()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        var user = new AppUser { Id = Guid.NewGuid(), Email = "notify@example.invalid", DisplayName = "Test" };
        var id = Guid.NewGuid();
        await using (var seed = database.Open())
        {
            seed.AddRange(user,
                new NotificationDeviceRegistration
                {
                    Id = Guid.NewGuid(), UserId = user.Id, InstallationId = "local", Platform = "android", PushToken = "fake"
                },
                new NotificationOutboxItem
                {
                    Id = id, UserId = user.Id, Kind = "recommendation", Title = "Test", Body = "Body",
                    DeduplicationKey = "previous", ScheduledForUtc = DateTimeOffset.UtcNow.AddMinutes(-1)
                });
            await seed.SaveChangesAsync();
        }

        var log = new CapturedLog<LoggingNotificationSender>();
        var options = OptionsFactory.Create(new NotificationWorkerOptions());
        var scopes = 0;
        var services = new ServiceCollection()
            .AddSingleton(options)
            .AddSingleton<INotificationSender>(new LoggingNotificationSender(log))
            .AddSingleton<ILogger<TravelNotificationScheduler>>(NullLogger<TravelNotificationScheduler>.Instance)
            .AddScoped<TravelNotificationScheduler>()
            .AddScoped(_ => ++scopes == 1
                ? throw new InvalidOperationException("Synthetic failure creating the enqueue context")
                : database.Open());
        await using var provider = services.BuildServiceProvider();
        using var worker = new NotificationWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            options, NullLogger<NotificationWorker>.Instance);
        await worker.RunOnceAsync(default);
        Assert.Equal(2, scopes);
        Assert.Contains($"NotificationId={id}", log.Output);
        await using var verify = database.Open();
        var notification = await verify.NotificationOutboxItems.SingleAsync();
        Assert.Equal(NotificationOutboxStatuses.Sent, notification.Status);
        Assert.Equal(1, notification.AttemptCount);
    }
}
