using Microsoft.Extensions.Logging;

namespace TravelCompanion.Mobile.Services;

public sealed class OfflineSyncCoordinator(
    OfflineMutationQueueService mutationQueue,
    AuthSessionService sessionService,
    TravelCompanionApiClient apiClient,
    MobileSyncStateStore syncStateStore,
    MobileBootstrapStore bootstrapStore,
    MobileDiscoverStore discoverStore,
    MobileTodayStore todayStore,
    FreeMapStore freeMapStore,
    FavoritesService favorites,
    JournalStore journalStore,
    ExpenseStore expenseStore,
    ILogger<OfflineSyncCoordinator> logger)
{
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private bool _started;

    public event EventHandler<int>? PendingCountChanged;

    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        Connectivity.Current.ConnectivityChanged += OnConnectivityChanged;
        sessionService.SyncRequested += (_, _) => _ = RefreshSessionSafelyAsync();
        TriggerSynchronize();
    }

    public void TriggerSynchronize() => _ = SynchronizeSafelyAsync();

    public Task<OfflineMutationReplayResult> SynchronizeAsync(CancellationToken cancellationToken = default) =>
        SynchronizeCoreAsync(force: false, cancellationToken);

    private async Task<OfflineMutationReplayResult> SynchronizeCoreAsync(bool force, CancellationToken cancellationToken)
    {
        if (!await _syncLock.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            // A normal replay may reuse a recent check. A reconnect or activation
            // must still revalidate settings, without replaying the queue twice.
            if (force) await RefreshSettingsAsync(cancellationToken).ConfigureAwait(false);
            return new OfflineMutationReplayResult(0, 0, 0);
        }

        try
        {
            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
            {
                await PublishPendingCountAsync(cancellationToken).ConfigureAwait(false);
                return new OfflineMutationReplayResult(0, 0, 0);
            }

            var token = await sessionService.GetTokenAsync().ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(token))
            {
                await PublishPendingCountAsync(cancellationToken).ConfigureAwait(false);
                return new OfflineMutationReplayResult(0, 0, 0);
            }

            var result = await mutationQueue
                .ReplayPendingAsync(token, cancellationToken)
                .ConfigureAwait(false);
            if (sessionService.CurrentTripId.HasValue)
                await expenseStore.ReplayPendingAsync(cancellationToken).ConfigureAwait(false);
            if (sessionService.CurrentTripId.HasValue)
                await journalStore.ReplayPendingAsync(cancellationToken).ConfigureAwait(false);
            await SynchronizeVersionsAsync(token, force, cancellationToken).ConfigureAwait(false);
            await favorites.ReplayAsync(cancellationToken).ConfigureAwait(false);
            await PublishPendingCountAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }
        finally
        {
            _syncLock.Release();
        }
    }

    public async Task<bool> RefreshSettingsAsync(CancellationToken cancellationToken = default)
    {
        if (!sessionService.HasSession || Connectivity.Current.NetworkAccess != NetworkAccess.Internet) return false;
        var version = sessionService.ContextVersion;
        var token = await sessionService.GetTokenAsync().ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(token) || version != sessionService.ContextVersion) return false;
        return await SynchronizeVersionsCoreAsync(token, force: true, cancellationToken).ConfigureAwait(false)
            && sessionService.HasFeatureSettings;
    }

    public Task SynchronizeVersionsAsync(
        string token,
        bool force,
        CancellationToken cancellationToken = default) =>
        SynchronizeVersionsCoreAsync(token, force, cancellationToken);

    private async Task<bool> SynchronizeVersionsCoreAsync(string token, bool force, CancellationToken cancellationToken)
    {
        var context = sessionService.ContextVersion;
        var denials = sessionService.AccessDenials;
        var user = sessionService.CurrentUserId;
        var trip = sessionService.CurrentTripId;
        bool IsCurrent() => sessionService.ContextVersion == context && sessionService.AccessDenials == denials
            && sessionService.HasSession && sessionService.HasKnownValidAccess
            && sessionService.CurrentUserId == user && sessionService.CurrentTripId == trip;

        var check = await syncStateStore.CheckWithStatusAsync(force, cancellationToken).ConfigureAwait(false);
        if (check is null) return false;
        var comparison = check.Comparison;
        // Only a changed trial can advance this check's version. Never adopt an
        // unrelated context change that arrived after the check was applied.
        if (comparison.Current.TrialAccess?.IsTrial == true && check.ContextVersion == context + 1)
            context = check.ContextVersion;
        if (!IsCurrent() || await sessionService.GetTokenAsync().ConfigureAwait(false) != token || !IsCurrent()) return false;
        await ApplyVersionsAsync(token, comparison, context, IsCurrent, cancellationToken).ConfigureAwait(false);
        return check.Revalidated && IsCurrent();
    }

    private async Task ApplyVersionsAsync(string token, MobileSyncComparison comparison, long context,
        Func<bool> IsCurrent, CancellationToken cancellationToken)
    {
        var pending = await bootstrapStore.NeedsItineraryAsync(comparison.Current, cancellationToken).ConfigureAwait(false);
        if (!IsCurrent()) return;
        comparison = comparison with { ItineraryChanged = pending };

        if (comparison.RequiresScopeRecovery)
        {
            // A missing sync-state entry does not imply that the domain caches are new.
            // Recover each persisted scope once so an older cache cannot become permanently
            // accepted after the server answers 304 on subsequent checks.
            var hasBootstrapCache = !sessionService.IsFreeMapPreview
                && await bootstrapStore
                    .GetCachedAsync(comparison.Current.DestinationSlug, cancellationToken)
                    .ConfigureAwait(false) is not null;
            var hasFreeCatalogCache = sessionService.IsFreeMapPreview
                && await freeMapStore.GetCachedCitiesAsync(cancellationToken).ConfigureAwait(false) is not null;

            if (!IsCurrent()) return;
            if (!hasBootstrapCache && !hasFreeCatalogCache && !pending)
            {
                // First installation: the owning screen performs the single bootstrap/catalog load.
                return;
            }

            comparison = comparison with
            {
                CatalogChanged = comparison.Current.CatalogAvailable && hasBootstrapCache,
                DocumentsChanged = hasBootstrapCache && comparison.Current.TripId.HasValue,
                TodayChanged = hasBootstrapCache,
                FreeCatalogChanged = comparison.Current.CatalogAvailable && hasFreeCatalogCache,
                RequiresScopeRecovery = false
            };
        }

        if (!IsCurrent()) return;
        if (comparison.CatalogChanged || comparison.ItineraryChanged || comparison.TodayChanged)
        {
            // Invalidate derived views before publishing a new schedule so the visible day reloads once.
            await todayStore.InvalidateAllAsync().ConfigureAwait(false);
        }

        if (!IsCurrent()) return;
        if (comparison.CatalogChanged)
        {
            // A cold start can have a persisted bootstrap without a corresponding memory entry.
            var cached = await bootstrapStore.GetCachedAsync(comparison.Current.DestinationSlug, cancellationToken)
                .ConfigureAwait(false);
            if (!IsCurrent()) return;
            discoverStore.Invalidate();
            var discover = await discoverStore.RefreshAsync(token, comparison.Current.DestinationSlug, cancellationToken).ConfigureAwait(false);
            if (!IsCurrent()) return;
            if (discover is not null && cached is not null)
            {
                var packages = await apiClient.GetPackagesAsync(comparison.Current.DestinationSlug, token, cancellationToken).ConfigureAwait(false);
                if (!IsCurrent()) return;
                if (await bootstrapStore.ApplyCatalogAsync(discover, packages, cancellationToken).ConfigureAwait(false))
                    await syncStateStore.AcknowledgeCatalogAsync(comparison.Current, context, cancellationToken).ConfigureAwait(false);
            }
            else if (discover is not null)
                await syncStateStore.AcknowledgeCatalogAsync(comparison.Current, context, cancellationToken).ConfigureAwait(false);
            if (!IsCurrent()) return;
        }

        if (comparison.ItineraryChanged)
        {
            await bootstrapStore.RefreshItineraryAsync(token, comparison.Current, cancellationToken).ConfigureAwait(false);
            if (!IsCurrent()) return;
        }

        // Keep the previous document snapshot until its replacement is saved.
        // DocsViewModel compares its version with sync state before refreshing it.

        if (comparison.FreeCatalogChanged)
        {
            await freeMapStore.ClearAsync().ConfigureAwait(false);
        }
    }

    public async Task PublishPendingCountAsync(CancellationToken cancellationToken = default)
    {
        var context = sessionService.ContextVersion;
        var count = sessionService.HasSession
            ? await mutationQueue.GetPendingCountAsync(cancellationToken).ConfigureAwait(false)
            : 0;
        if (context == sessionService.ContextVersion) PendingCountChanged?.Invoke(this, count);
    }

    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs args)
    {
        if (args.NetworkAccess == NetworkAccess.Internet)
        {
            TriggerSynchronize();
        }
    }

    private async Task SynchronizeSafelyAsync()
    {
        try
        {
            await SynchronizeCoreAsync(force: true, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Offline mutation synchronization failed.");
        }
    }

    private async Task RefreshSessionSafelyAsync()
    {
        try { await RefreshSettingsAsync().ConfigureAwait(false); }
        catch (Exception exception) { logger.LogWarning(exception, "Session settings synchronization failed."); }
    }
}
