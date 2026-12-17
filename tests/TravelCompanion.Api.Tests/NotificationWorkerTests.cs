using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Notifications.Worker;
using TravelCompanion.Notifications.Worker.Options;
using TravelCompanion.Notifications.Worker.Services;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace TravelCompanion.Api.Tests;

public sealed class NotificationWorkerTests
{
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
