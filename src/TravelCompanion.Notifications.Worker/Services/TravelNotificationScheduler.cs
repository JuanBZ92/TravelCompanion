using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Notifications.Worker.Options;
using TravelCompanion.Shared;

namespace TravelCompanion.Notifications.Worker.Services;

public sealed class TravelNotificationScheduler(
    TravelCompanionDbContext dbContext,
    IOptions<NotificationWorkerOptions> options,
    INotificationSender sender,
    ILogger<TravelNotificationScheduler> logger)
{
    private const string ScheduleReminderKind = "schedule_reminder";

    public async Task<int> EnqueueUpcomingScheduleRemindersAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var workerOptions = options.Value;
        var from = now.AddMinutes(-Math.Max(0, workerOptions.StaleNotificationGraceMinutes));
        var until = now.AddHours(workerOptions.LookAheadHours);
        var reservations = await dbContext.Reservations.AsNoTracking().Include(r => r.Trip)
            .Where(r => r.Trip != null && !r.Trip.IsArchived && r.Trip.AppUserId != null
                && r.Trip.PublicationStatus == TripPublicationStatus.Published
                && r.ReminderAtUtc >= from && r.ReminderAtUtc <= until)
            .OrderBy(r => r.ReminderAtUtc).ToListAsync(cancellationToken);

        var added = 0;
        foreach (var reservation in reservations)
        {
            if (Describe(reservation, english: false) is not { } reminder) continue;
            var key = $"schedule:{reservation.Id}:at:{reminder.NotifyAtUtc.UtcTicks}";
            if (await dbContext.NotificationOutboxItems.AnyAsync(n => n.DeduplicationKey == key, cancellationToken))
                continue;
            dbContext.NotificationOutboxItems.Add(new NotificationOutboxItem
            {
                Id = Guid.NewGuid(),
                UserId = reservation.Trip!.AppUserId!.Value,
                ReservationId = reservation.Id,
                DeduplicationKey = key,
                Kind = ScheduleReminderKind,
                Title = LimitTitle(reminder.Title),
                Body = reminder.Body,
                DeepLink = $"travelcompanion://schedule/{reservation.Id}",
                ScheduledForUtc = reminder.NotifyAtUtc,
                CreatedAtUtc = now
            });
            added++;
        }

        if (added > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation(
            "Schedule reminder enqueue complete. ReservationsScanned={ReservationCount}; NotificationsAdded={NotificationCount}.",
            reservations.Count,
            added);

        return added;
    }

    public async Task<int> DispatchDueNotificationsAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var workerOptions = options.Value;
        var notifications = await dbContext.NotificationOutboxItems
            .Where(notification =>
                notification.Status == NotificationOutboxStatuses.Pending
                && notification.ScheduledForUtc <= now)
            .OrderBy(notification => notification.ScheduledForUtc)
            .Take(workerOptions.SendBatchSize)
            .ToListAsync(cancellationToken);

        if (notifications.Count == 0)
        {
            return 0;
        }

        var userIds = notifications.Select(notification => notification.UserId).Distinct().ToList();
        var devices = await dbContext.NotificationDeviceRegistrations
            .Where(device => userIds.Contains(device.UserId) && device.DisabledAtUtc == null)
            .ToListAsync(cancellationToken);

        var sentOrSkipped = 0;
        foreach (var notification in notifications)
        {
            Reservation? reservation = null;
            if (notification.Kind == ScheduleReminderKind)
            {
                reservation = await dbContext.Reservations.AsNoTracking().Include(item => item.Trip)
                    .FirstOrDefaultAsync(item => item.Id == notification.ReservationId, cancellationToken);
                var stillValid = reservation?.Trip is { IsArchived: false, PublicationStatus: TripPublicationStatus.Published } trip
                    && trip.AppUserId == notification.UserId
                    // A late booking may start only half an hour after its single deadline.
                    && now < notification.ScheduledForUtc.AddMinutes(30)
                    && notification.ScheduledForUtc >= now.AddMinutes(-Math.Max(0, workerOptions.StaleNotificationGraceMinutes))
                    && Describe(reservation, english: false)?.NotifyAtUtc == notification.ScheduledForUtc;
                if (!stillValid)
                {
                    notification.Status = NotificationOutboxStatuses.Skipped;
                    notification.SkippedAtUtc = now;
                    notification.LastError = "Reservation changed, removed, or reminder expired.";
                    sentOrSkipped++;
                    continue;
                }
            }
            var userDevices = devices
                .Where(device => device.UserId == notification.UserId && IsEnabledForNotification(device, notification))
                .ToList();

            if (userDevices.Count == 0)
            {
                notification.Status = NotificationOutboxStatuses.Skipped;
                notification.SkippedAtUtc = now;
                notification.LastError = "No active notification devices for user.";
                sentOrSkipped++;
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (reservation is null)
                    await sender.SendAsync(notification, userDevices, cancellationToken);
                else
                {
                    foreach (var group in userDevices.GroupBy(d => d.Locale?.StartsWith("en", StringComparison.OrdinalIgnoreCase) == true))
                    {
                        var text = Describe(reservation, group.Key)!;
                        notification.Title = LimitTitle(text.Title);
                        notification.Body = text.Body;
                        await sender.SendAsync(notification, group.ToList(), cancellationToken);
                    }
                }
                notification.Status = NotificationOutboxStatuses.Sent;
                notification.SentAtUtc = now;
                notification.AttemptCount++;
                notification.LastError = null;
                sentOrSkipped++;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                notification.Status = NotificationOutboxStatuses.Failed;
                notification.FailedAtUtc = now;
                notification.AttemptCount++;
                notification.LastError = ex.GetType().Name;
                logger.LogWarning(
                    "Notification dispatch failed. NotificationId={NotificationId}; Error={ErrorType}; AttemptCount={AttemptCount}.",
                    notification.Id,
                    ex.GetType().Name,
                    notification.AttemptCount);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return sentOrSkipped;
    }

    private static bool IsEnabledForNotification(
        NotificationDeviceRegistration device,
        NotificationOutboxItem notification)
    {
        return notification.Kind == ScheduleReminderKind
            ? device.ScheduleRemindersEnabled
            : device.RecommendationNotificationsEnabled;
    }

    private static TravelCompanion.Shared.Dtos.ReservationReminderDto? Describe(Reservation item, bool english) =>
        ReservationReminderPolicy.IsEligible(item.Type, item.TimePrecision, item.PlanningKind, item.Flexibility)
            ? ReservationReminderPolicy.Describe(item.Id, item.Type, item.Date, item.StartsAt,
                item.TimeZoneId ?? item.Trip!.TimeZoneId, item.Title, item.ReminderAtUtc, english)
            : null;

    private static string LimitTitle(string title)
    {
        const int maxLength = 160;
        if (title.Length <= maxLength) return title;
        var end = StringInfo.ParseCombiningCharacters(title).Last(start => start <= maxLength);
        return title[..end];
    }
}
