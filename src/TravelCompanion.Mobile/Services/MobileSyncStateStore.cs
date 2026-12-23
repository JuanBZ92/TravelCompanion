using Microsoft.Extensions.Logging;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed class MobileSyncStateStore(
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    OfflineCacheService offlineCacheService,
    ILogger<MobileSyncStateStore> logger)
{
    private static readonly TimeSpan BackgroundCheckInterval = TimeSpan.FromMinutes(15);
    private readonly object _checkLock = new();
    // Checks and local acknowledgements share one cache entry. Only serialize the disk update.
    private readonly SemaphoreSlim _entryWrites = new(1, 1);
    internal sealed record SyncCheck(MobileSyncComparison Comparison, bool Revalidated, long ContextVersion);
    private Task<SyncCheck?>? _checkTask;
    private string? _checkKey;
    private bool _checkForce;

    public async Task<MobileSyncComparison?> CheckAsync(
        bool force = false,
        CancellationToken cancellationToken = default) =>
        (await CheckWithStatusAsync(force, cancellationToken).ConfigureAwait(false))?.Comparison;

    internal async Task<SyncCheck?> CheckWithStatusAsync(bool force, CancellationToken cancellationToken)
    {
        var context = CaptureContext();
        Task<SyncCheck?> checkTask;
        var forceFollowUp = false;
        lock (_checkLock)
        {
            if (_checkTask is null || _checkTask.IsCompleted || !string.Equals(_checkKey, context.Key, StringComparison.Ordinal))
            {
                _checkKey = context.Key;
                _checkForce = force;
                // This request belongs to the session, not to the first page that requested it.
                _checkTask = CheckCoreAsync(context, force, CancellationToken.None);
            }
            else
            {
                logger.LogInformation("Mobile sync-state check joined an equivalent in-flight request.");
                forceFollowUp = force && !_checkForce;
            }

            checkTask = _checkTask;
        }

        SyncCheck? check;
        try
        {
            check = await checkTask.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (checkTask.IsCompleted)
            {
                lock (_checkLock)
                {
                    if (ReferenceEquals(_checkTask, checkTask))
                    {
                        _checkTask = null;
                        _checkKey = null;
                        _checkForce = false;
                    }
                }
            }
        }

        return forceFollowUp && check is { Revalidated: false } && IsCurrent(context)
            ? await CheckWithStatusAsync(force: true, cancellationToken).ConfigureAwait(false)
            : check;
    }

    internal Task AcknowledgeItineraryVersionAsync(
        int revision, long expectedContextVersion,
        CancellationToken cancellationToken = default)
    {
        var context = CaptureContext();
        if (context.ContextVersion != expectedContextVersion) return Task.CompletedTask;
        return UpdateEntryAsync(context, entry => entry.State.TripId != context.TripId
            || entry.State.ItineraryVersion >= revision ? null : entry with
        {
            State = entry.State with { ItineraryVersion = revision },
            ETag = null,
            CheckedAtUtc = DateTimeOffset.UtcNow
        }, cancellationToken);
    }

    public Task AcknowledgeCatalogAsync(MobileSyncStateDto applied, long contextVersion, CancellationToken ct)
    {
        var context = CaptureContext();
        if (context.ContextVersion != contextVersion) return Task.CompletedTask;
        return UpdateEntryAsync(context, entry => entry.CatalogRefreshPending && entry.State == applied
            ? entry with { CatalogRefreshPending = false } : null, ct);
    }

    private async Task UpdateEntryAsync(SyncContext context,
        Func<MobileSyncCacheEntry, MobileSyncCacheEntry?> update, CancellationToken ct)
    {
        await _entryWrites.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var cached = await offlineCacheService.GetAsync<MobileSyncCacheEntry>(context.CacheKey, ct).ConfigureAwait(false);
            if (!IsCurrent(context) || cached is null || update(cached.Value) is not { } entry) return;
            await offlineCacheService.SaveAsync(context.CacheKey, entry,
                CreateSyncMetadata(context, entry.State), ct).ConfigureAwait(false);
        }
        finally { _entryWrites.Release(); }
    }

    public async Task ClearAsync()
    {
        var key = GetCacheKey();
        await _entryWrites.WaitAsync().ConfigureAwait(false);
        try { await offlineCacheService.DeleteAsync(key).ConfigureAwait(false); }
        finally { _entryWrites.Release(); }
    }

    public async Task<MobileSyncStateDto?> GetCachedStateAsync(CancellationToken cancellationToken = default)
    {
        var context = CaptureContext();
        var cached = await offlineCacheService.GetAsync<MobileSyncCacheEntry>(context.CacheKey, cancellationToken);
        return IsCurrent(context) && cached is not null ? FilterCachedFeatures(cached.Value.State) : null;
    }

    private bool MatchesFeatures(MobileSyncStateDto state) => state.Features is null
        ? !sessionService.HasFeatureSettings
        : sessionService.HasFeatureSettings && state.Features == sessionService.Features;

    private MobileSyncStateDto FilterCachedFeatures(MobileSyncStateDto state) =>
        MatchesFeatures(state) ? state : state with { Features = null };

    public async Task<OfflineCacheMetadata> CreateCacheMetadataAsync(
        string dataScope,
        string fallbackDataVersion,
        Guid? destinationId = null,
        string? destinationSlug = null,
        CancellationToken cancellationToken = default)
    {
        var context = CaptureContext();
        var cached = await offlineCacheService
            .GetAsync<MobileSyncCacheEntry>(context.CacheKey, cancellationToken)
            .ConfigureAwait(false);
        var state = cached?.Value.State;
        return new OfflineCacheMetadata(
            context.UserId,
            state?.TripId ?? context.TripId,
            state?.DestinationId ?? destinationId,
            state?.DestinationSlug ?? destinationSlug,
            System.Globalization.CultureInfo.CurrentUICulture.Name,
            dataScope,
            ResolveDataVersion(dataScope, state) ?? fallbackDataVersion);
    }

    private async Task<SyncCheck?> CheckCoreAsync(
        SyncContext context,
        bool force,
        CancellationToken cancellationToken)
    {
        var cached = await offlineCacheService
            .GetAsync<MobileSyncCacheEntry>(context.CacheKey, cancellationToken)
            .ConfigureAwait(false);
        if (!IsCurrent(context)) return null;
        var matchesAccess = sessionService.HasKnownValidAccess && cached is not null && MatchesFeatures(cached.Value.State);
        if (!force && matchesAccess && cached is not null && DateTimeOffset.UtcNow - cached.Value.CheckedAtUtc < BackgroundCheckInterval)
        {
            return new(cached.Value.Compare(cached.Value.State), false, context.ContextVersion);
        }

        var token = await sessionService.GetTokenAsync().ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(token) || !IsCurrent(context)) return null;
        var result = await apiClient
            .GetMobileSyncStateAsync(token, matchesAccess ? cached?.Value.ETag : null, cancellationToken)
            .ConfigureAwait(false);
        if (!IsCurrent(context)) return null;
        if (result.Status is ApiCallStatus.Unauthorized or ApiCallStatus.Forbidden)
        {
            if (result.Status == ApiCallStatus.Unauthorized)
                sessionService.ExpireIfCurrent(context.ContextVersion);
            else
                sessionService.HideFeaturesIfCurrent(context.ContextVersion);
            return null;
        }
        if (result is { Status: ApiCallStatus.Success, NotModified: false, State: { } state })
        {
            if (sessionService.TryApplySyncState(state, context.ContextVersion, context.AccessDenials) is not { } applied) return null;
            context = context with { ContextVersion = applied };
        }

        await _entryWrites.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // An edit or a catalog acknowledgement may have completed while HTTP was in flight.
            var latest = (await offlineCacheService.GetAsync<MobileSyncCacheEntry>(
                context.CacheKey, cancellationToken).ConfigureAwait(false))?.Value;
            if (!IsCurrent(context)) return null;
            if (result.Status != ApiCallStatus.Success)
            {
                logger.LogInformation("Sync-state check kept cached content. Status={Status}.", result.Status);
                if (latest is null) return null;
                var fallback = FilterCachedFeatures(latest.State);
                return new(new MobileSyncComparison(fallback, fallback, false, false, false, false, false, false),
                    false, context.ContextVersion);
            }

            MobileSyncCacheEntry entry;
            if (result.NotModified)
            {
                if (!matchesAccess || latest is null || cached?.Value.ETag is null) return null;
                if (latest.ETag != cached.Value.ETag) return new(latest.Compare(latest.State), true, context.ContextVersion);
                entry = latest with { CheckedAtUtc = DateTimeOffset.UtcNow, ETag = result.ETag ?? latest.ETag };
            }
            else
            {
                if (result.State is not { } received) return null;
                entry = MobileSyncCacheEntry.Observe(latest, received, result.ETag);
                if (latest is not null && context.TripId.HasValue && received.TripId == context.TripId
                    && latest.State.TripId == context.TripId && latest.State.ItineraryVersion > received.ItineraryVersion)
                {
                    // Keep the other server fields, but a merged state has no matching validator.
                    entry = entry with
                    {
                        State = entry.State with { ItineraryVersion = latest.State.ItineraryVersion },
                        ETag = null
                    };
                }
            }
            await offlineCacheService.SaveAsync(context.CacheKey, entry,
                CreateSyncMetadata(context, entry.State), cancellationToken).ConfigureAwait(false);
            return IsCurrent(context) ? new(entry.Compare(latest?.State), true, context.ContextVersion) : null;
        }
        finally { _entryWrites.Release(); }
    }

    private SyncContext CaptureContext()
    {
        var contextVersion = sessionService.ContextVersion;
        var denials = sessionService.AccessDenials;
        var userId = sessionService.CurrentUserId;
        var tripId = sessionService.CurrentTripId;
        var cacheKey = GetCacheKey();
        return new SyncContext(userId, tripId, contextVersion, denials, cacheKey, $"{contextVersion}:{denials}:{cacheKey}");
    }

    private bool IsCurrent(SyncContext context) =>
        context.ContextVersion == sessionService.ContextVersion
        && context.AccessDenials == sessionService.AccessDenials
        && context.UserId == sessionService.CurrentUserId
        && context.TripId == sessionService.CurrentTripId;

    private string GetCacheKey() => $"mobile-sync-state-v2-{sessionService.SyncScope}";

    private static OfflineCacheMetadata CreateSyncMetadata(SyncContext context, MobileSyncStateDto state) => new(
        context.UserId,
        state.TripId ?? context.TripId,
        state.DestinationId,
        state.DestinationSlug,
        System.Globalization.CultureInfo.CurrentUICulture.Name,
        "sync-state",
        $"catalog:{state.CatalogVersion};itinerary:{state.ItineraryVersion};documents:{state.DocumentsVersion};today:{state.TodayPersonalizationVersion};free:{state.FreeCatalogVersion}");

    private static string? ResolveDataVersion(string dataScope, MobileSyncStateDto? state)
    {
        if (state is null) return null;
        return dataScope switch
        {
            "bootstrap" => $"catalog:{state.CatalogVersion};itinerary:{state.ItineraryVersion}",
            "catalog" => state.CatalogVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "itinerary" => state.ItineraryVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "documents" => state.DocumentsVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "today" => $"catalog:{state.CatalogVersion};itinerary:{state.ItineraryVersion};personalization:{state.TodayPersonalizationVersion}",
            "free-catalog" => state.FreeCatalogVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => null
        };
    }

    private sealed record SyncContext(Guid? UserId, Guid? TripId, long ContextVersion, long AccessDenials, string CacheKey, string Key);
}
