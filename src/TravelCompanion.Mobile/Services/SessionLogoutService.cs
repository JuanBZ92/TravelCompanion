using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Services;

public sealed class SessionLogoutService(
    AuthSessionService sessionService,
    TravelCompanionApiClient apiClient,
    MobileBootstrapStore bootstrapStore,
    MobileDiscoverStore discoverStore,
    MobileTodayStore todayStore,
    MobileSyncStateStore syncStateStore,
    BuilderTripStore builderTripStore,
    FreeMapStore freeMapStore,
    OfflineCacheService offlineCacheService,
    OfflineSyncCoordinator syncCoordinator,
    PendingItineraryActionStore pendingItineraryActionStore,
    IServiceProvider serviceProvider)
{
    private readonly SemaphoreSlim _logoutLock = new(1, 1);

    public async Task LogoutAsync(Func<Task>? leaveAuthenticatedScreen = null)
    {
        var expectedContextVersion = sessionService.ContextVersion;
        await _logoutLock.WaitAsync();
        try
        {
            await sessionService.LogoutAsync(expectedContextVersion, async userId =>
            {
                if (leaveAuthenticatedScreen is not null) await leaveAuthenticatedScreen();
                await ResetContentCoreAsync(userId, preservePendingItineraryAction: false);
            }, apiClient.LogoutAsync);

            await TryClearAsync(() => syncCoordinator.PublishPendingCountAsync());
        }
        finally
        {
            _logoutLock.Release();
        }
    }

    public async Task ResetContentAsync(
        Guid? userId,
        bool preservePendingItineraryAction = false,
        long? expectedContextVersion = null,
        Guid? retainBuilderTrip = null,
        CancellationToken cancellationToken = default)
    {
        await _logoutLock.WaitAsync(cancellationToken);
        try
        {
            await ResetContentCoreAsync(userId, preservePendingItineraryAction, expectedContextVersion,
                retainBuilderTrip, cancellationToken);
        }
        finally
        {
            _logoutLock.Release();
        }
    }

    private async Task ResetContentCoreAsync(
        Guid? userId,
        bool preservePendingItineraryAction,
        long? expectedContextVersion = null,
        Guid? retainBuilderTrip = null,
        CancellationToken cancellationToken = default)
    {
        // A reset queued by Account can outlive the session that requested it.
        bool Current() => !cancellationToken.IsCancellationRequested
            && (!expectedContextVersion.HasValue || sessionService.ContextVersion == expectedContextVersion);
        Task ClearIfCurrentAsync(Func<Task> clear) => Current() ? TryClearAsync(clear) : Task.CompletedTask;
        if (!Current()) return;
        await ClearIfCurrentAsync(TripDocumentStore.ClearPreviewsAsync);
        await ClearIfCurrentAsync(JournalPdfExporter.ClearAsync);
        await ClearIfCurrentAsync(ExpenseCsvExport.ClearAsync);
        await ClearIfCurrentAsync(() => serviceProvider.GetRequiredService<ReservationReminderService>().ClearAsync());
        if (!Current()) return;
        freeMapStore.CancelPendingCacheAccess();
        await ClearIfCurrentAsync(() => bootstrapStore.ClearUserCacheAsync(userId));
        await ClearIfCurrentAsync(() => discoverStore.ClearUserCacheAsync(userId));
        await ClearIfCurrentAsync(() => todayStore.ClearUserCacheAsync(userId));
        await ClearIfCurrentAsync(syncStateStore.ClearAsync);
        // Confirming a pass keeps this same owner's offline dates, hotels and visits.
        // Logout, account switches and trip changes still discard the builder setup.
        if (!retainBuilderTrip.HasValue || !expectedContextVersion.HasValue || !sessionService.HasSession
            || userId != sessionService.CurrentUserId || retainBuilderTrip != sessionService.CurrentTripId
            || sessionService.AccessMode != TravelCompanion.Shared.SessionAccessMode.Builder)
            await ClearIfCurrentAsync(builderTripStore.ClearAsync);
        await ClearIfCurrentAsync(freeMapStore.ClearAsync);
        await ClearIfCurrentAsync(() => offlineCacheService.DeleteByPrefixAndSuffixAsync(
            "mobile-docs-",
            $"-{userId?.ToString() ?? "anonymous"}"));
        await ClearIfCurrentAsync(() => syncCoordinator.PublishPendingCountAsync());

        if (!Current()) return;
        if (!preservePendingItineraryAction)
        {
            pendingItineraryActionStore.Clear();
        }

        foreach (var resettable in serviceProvider.GetServices<ISessionStateResettable>())
        {
            await ClearIfCurrentAsync(() =>
            {
                resettable.ResetForNewSession();
                return Task.CompletedTask;
            });
        }
    }

    private static async Task TryClearAsync(Func<Task> clear)
    {
        try
        {
            await clear();
        }
        catch
        {
            // A damaged cache must not prevent the user from ending the session.
        }
    }
}
