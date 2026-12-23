namespace TravelCompanion.Mobile;

public partial class App : Application
{
	public App()
	{
		TravelCompanion.Mobile.Services.LocalizationResourceManager.Instance.Initialize();
        var cleanupStart = System.Diagnostics.Stopwatch.GetTimestamp();
        var cleanupAllocation = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            Services.ExpenseCsvExport.ClearAsync().GetAwaiter().GetResult();
            Services.TripDocumentStore.ClearPreviewsAsync().GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Services.ClientDiagnostics.Record("preview_cleanup_failed", exception: exception);
        }
        finally
        {
            var cleanupTicks = System.Diagnostics.Stopwatch.GetTimestamp() - cleanupStart;
            Services.ClientDiagnostics.Record("preview_cleanup_measured", new() { ElapsedTicks = cleanupTicks,
                TickFrequency = System.Diagnostics.Stopwatch.Frequency,
                ElapsedMs = (long)System.Diagnostics.Stopwatch.GetElapsedTime(cleanupStart).TotalMilliseconds,
                AllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - cleanupAllocation });
        }
        InitializeComponent();
        ApplyAppearance(Services.TripAppearance.Resolve(Services.TripAppearance.Mode, DateTimeOffset.UtcNow, null));
	}

    internal void ApplyAppearance(Services.TripAppearancePlan plan)
    {
        UserAppTheme = plan.IsNight ? AppTheme.Dark : AppTheme.Light;
        Services.RevampPalette.Apply(this, UserAppTheme);
#if ANDROID
        // Android edge-to-edge uses the app's background under the system bars.
        if (Platform.CurrentActivity?.Window is { } window &&
            AndroidX.Core.View.WindowCompat.GetInsetsController(window, window.DecorView) is { } bars)
        {
            bars.AppearanceLightStatusBars = !plan.IsNight;
            bars.AppearanceLightNavigationBars = !plan.IsNight;
        }
#endif
    }

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new AppShell());
        Services.TripAppearanceWindow.Attach(this, window, MauiProgram.Services);
        window.Created += (_, _) => Services.ClientDiagnostics.Record("window_created");
        window.Deactivated += (_, _) => Services.ClientDiagnostics.Record("window_deactivated");
        window.Stopped += (_, _) => Services.ClientDiagnostics.Record("window_stopped");
        window.Resumed += (_, _) => Services.ClientDiagnostics.Record("window_resumed");
        window.Destroying += (_, _) => Services.ClientDiagnostics.Record("window_destroying");
        PageAppearing += (_, page) => Services.ClientDiagnostics.Record("page_appearing", new() { Page = page.GetType().Name });
		var syncCoordinator = MauiProgram.Services.GetRequiredService<TravelCompanion.Mobile.Services.OfflineSyncCoordinator>();
		var purchaseRecovery = MauiProgram.Services.GetRequiredService<TravelCompanion.Mobile.Services.StorePurchaseRecoveryService>();
        var analytics = MauiProgram.Services.GetRequiredService<Services.ProductAnalyticsQueueService>();
        analytics.Start();
		syncCoordinator.Start();
		var reminders = MauiProgram.Services.GetRequiredService<TravelCompanion.Mobile.Services.ReservationReminderService>();
		reminders.Start();
		window.Activated += async (_, _) =>
		{
            Services.ClientDiagnostics.Record("window_activated");
            _ = analytics.RetryWithdrawalAsync();
            try
            {
			    syncCoordinator.TriggerSynchronize();
			    await purchaseRecovery.RecoverAsync();
			    reminders.Refresh();
            }
            catch (OperationCanceledException exception)
            {
                // A network timeout or lifecycle cancellation must not escape async void.
                Services.ClientDiagnostics.Record("activation_canceled", exception: exception);
            }
            catch (Exception exception)
            {
                Services.ClientDiagnostics.Record("activation_failed", exception: exception);
            }
		};
		return window;
	}
}
