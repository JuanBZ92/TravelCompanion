using Microsoft.Extensions.Options;
using TravelCompanion.Notifications.Worker.Options;
using TravelCompanion.Notifications.Worker.Services;

namespace TravelCompanion.Notifications.Worker;

public sealed class NotificationWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<NotificationWorkerOptions> options,
    ILogger<NotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var workerOptions = options.Value;
        var pollInterval = TimeSpan.FromSeconds(Math.Max(10, workerOptions.PollIntervalSeconds));
        logger.LogInformation(
            "Notification worker starting. Enabled={Enabled}; PollInterval={PollInterval}; LookAheadHours={LookAheadHours}.",
            workerOptions.Enabled,
            pollInterval,
            workerOptions.LookAheadHours);

        while (!stoppingToken.IsCancellationRequested)
        {
            if (workerOptions.Enabled)
            {
                await RunOnceAsync(stoppingToken);
            }

            await Task.Delay(pollInterval, stoppingToken);
        }
    }

    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        await RunStepAsync("enqueue", scheduler => scheduler.EnqueueUpcomingScheduleRemindersAsync(now, cancellationToken));
        await RunStepAsync("dispatch", scheduler => scheduler.DispatchDueNotificationsAsync(now, cancellationToken));

        async Task RunStepAsync(string step, Func<TravelNotificationScheduler, Task<int>> run)
        {
            if (cancellationToken.IsCancellationRequested) return;
            try
            {
                // A failed enqueue must not leave tracked inserts in the dispatch context.
                using var scope = scopeFactory.CreateScope();
                var count = await run(scope.ServiceProvider.GetRequiredService<TravelNotificationScheduler>());
                logger.LogInformation("Notification worker {Step} complete. Count={Count}.", step, count);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                logger.LogError("Notification worker {Step} failed. Error={ErrorType}.", step, ex.GetType().Name);
            }
        }
    }
}
