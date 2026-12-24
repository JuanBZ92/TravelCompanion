using Microsoft.Extensions.Logging;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public interface ILocalReservationNotifications
{
    bool PreviewOnly => false;
    Task<bool> RequestPermissionAsync();
    Task ReplaceAsync(IReadOnlyList<ReservationReminderDto> reminders);
    Task ShowTestAsync(string title, string body);
}

public sealed class ReservationReminderService(AuthSessionService session, TravelCompanionApiClient api,
    MobileBootstrapStore bootstrap, ILocalReservationNotifications notifications, ILogger<ReservationReminderService> logger)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long _generation;
    private bool _started;

    public void Start()
    {
        if (_started || notifications.PreviewOnly) return;
        _started = true;
        session.StateChanged += (_, _) => Refresh();
        bootstrap.ScheduleUpdated += (_, _) => Refresh();
        api.ItineraryChanged += RefreshSafelyAsync;
        Connectivity.Current.ConnectivityChanged += (_, _) => Refresh();
        LocalizationResourceManager.Instance.CultureChanged += (_, _) => Refresh();
    }

    public void Refresh() => _ = RefreshSafelyAsync();

    public async Task ConfigureAsync()
    {
        if (notifications.PreviewOnly)
        {
            var english = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
            await Shell.Current.DisplayAlertAsync(english ? "Reminders" : "Recordatorios",
                LocalizationResourceManager.Instance["ItemReminderPreviewOnly"], english ? "OK" : "Entendido");
            return;
        }
        try
        {
            Preferences.Default.Set("reminder-exact-permission-offered", false);
            var allowed = await notifications.RequestPermissionAsync();
            if (allowed)
            {
                var scheduled = await RefreshAndCountAsync();
                var english = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
                var message = scheduled switch
                {
                    1 => english ? "1 reservation reminder scheduled."
                        : "Se programó 1 recordatorio de reserva.",
                    > 1 => english ? $"{scheduled} reservation reminders scheduled."
                        : $"Se programaron {scheduled} recordatorios de reservas.",
                    0 => english ? "Notifications are enabled. There are no upcoming reservation reminders."
                        : "Las notificaciones están activadas. No hay recordatorios de reservas pendientes.",
                    _ => english ? "Reminders could not be updated. Check your connection and try again."
                        : "No pudimos actualizar los recordatorios. Revisá tu conexión e intentá de nuevo."
                };
                await Shell.Current.DisplayAlertAsync(english ? "Reminders" : "Recordatorios", message,
                    english ? "OK" : "Entendido");
            }
            else
            {
                var english = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
                if (await Shell.Current.DisplayAlertAsync(english ? "Reminders" : "Recordatorios",
                    english ? "Enable notifications in your phone settings to receive reservation reminders."
                        : "Activá las notificaciones en los ajustes del teléfono para recibir los recordatorios.",
                    english ? "Settings" : "Ajustes", english ? "Cancel" : "Cancelar")) AppInfo.ShowSettingsUI();
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Unable to configure reminders.");
            var english = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
            await Shell.Current.DisplayAlertAsync(english ? "Reminders" : "Recordatorios",
                english ? "Reminders could not be updated. Try again."
                    : "No pudimos actualizar los recordatorios. Intentá de nuevo.",
                english ? "OK" : "Entendido");
        }
    }

    public async Task ClearAsync()
    {
        Interlocked.Increment(ref _generation);
        await _gate.WaitAsync();
        try { await notifications.ReplaceAsync([]); }
        finally { _gate.Release(); }
    }

    private async Task RefreshSafelyAsync() => _ = await RefreshAndCountAsync();

    private async Task<int?> RefreshAndCountAsync()
    {
        var generation = Interlocked.Increment(ref _generation);
        var context = session.ContextVersion;
        var user = session.CurrentUserId;
        var trip = session.CurrentTripId;
        bool IsCurrent() => generation == Interlocked.Read(ref _generation) && context == session.ContextVersion
            && user == session.CurrentUserId && trip == session.CurrentTripId;
        try
        {
            // Only changes to the native schedule need to serialize with ClearAsync.
            await _gate.WaitAsync();
            try
            {
                if (!IsCurrent()) return null;
                var scope = $"{user}:{trip}";
                if (Preferences.Default.Get("reminder-scope", "") != scope || !session.HasSession)
                {
                    await notifications.ReplaceAsync([]);
                    if (!IsCurrent()) return null;
                    Preferences.Default.Set("reminder-scope", scope);
                }
            }
            finally { _gate.Release(); }
            if (!IsCurrent() || !session.HasSession || !trip.HasValue) return null;
            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet) return null;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var token = await session.GetTokenAsync().WaitAsync(timeout.Token);
            if (string.IsNullOrEmpty(token) || !IsCurrent()) return null;
            var reminders = await api.GetReservationRemindersAsync(token, timeout.Token);
            if (!IsCurrent()) return null;
            var upcoming = reminders.Where(item => item.NotifyAtUtc > DateTimeOffset.UtcNow).Take(60).ToList();
            var allowed = upcoming.Count == 0 || await MainThread.InvokeOnMainThreadAsync(notifications.RequestPermissionAsync);
            await _gate.WaitAsync();
            try
            {
                if (!IsCurrent() || !session.HasSession) return null;
                // Revocation must also retire old alarms before permission is granted again.
                await notifications.ReplaceAsync(allowed ? upcoming : []);
                return allowed ? upcoming.Count : null;
            }
            finally { _gate.Release(); }
        }
        catch (Exception exception)
        {
            // Keep the last scheduled snapshot if offline; never crash login or itinerary edits.
            logger.LogWarning(exception, "Unable to synchronize reservation reminders.");
            return null;
        }
    }
}

public sealed class UnsupportedReservationNotifications : ILocalReservationNotifications
{
    public bool PreviewOnly => true;
    public Task<bool> RequestPermissionAsync() => Task.FromResult(false);
    public Task ReplaceAsync(IReadOnlyList<ReservationReminderDto> reminders) => Task.CompletedTask;
    public Task ShowTestAsync(string title, string body) => Task.CompletedTask;
}
