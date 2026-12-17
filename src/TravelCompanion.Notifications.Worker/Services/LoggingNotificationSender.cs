using TravelCompanion.Api.Models;

namespace TravelCompanion.Notifications.Worker.Services;

public sealed class LoggingNotificationSender(ILogger<LoggingNotificationSender> logger) : INotificationSender
{
    public Task SendAsync(
        NotificationOutboxItem notification,
        IReadOnlyList<NotificationDeviceRegistration> devices,
        CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Notification sender dry-run. NotificationId={NotificationId}; Kind={Kind}; DeviceCount={DeviceCount}.",
            notification.Id,
            notification.Kind,
            devices.Count);

        return Task.CompletedTask;
    }
}
