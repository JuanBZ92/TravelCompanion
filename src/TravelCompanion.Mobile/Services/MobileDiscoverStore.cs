using System.Diagnostics;
using Microsoft.Extensions.Logging;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed class MobileDiscoverStore(
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    OfflineCacheService offlineCacheService,
    MobileSyncStateStore syncStateStore,
    ILogger<MobileDiscoverStore> logger,
    MobileBootstrapStore? bootstrap = null)
{
    private static readonly TimeSpan FreshSnapshotLifetime = TimeSpan.FromMinutes(10);
    private bool _invalidated;
    private long _generation;
    private MobileDiscoverDto? _current;
    private DateTimeOffset? _currentSavedAt;
    private Guid? _currentUserId;
    private Guid? _currentTripId;
    private string? _currentLocale;
    private string? _currentAccess;
    private static string Locale => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
    private readonly InFlightRefresh<ApiCallResult<MobileDiscoverDto>> _refresh = new();

    public async Task<OfflineCacheResult<MobileDiscoverDto>?> GetCachedAsync(
        string? destinationSlug = null,
        CancellationToken cancellationToken = default)
    {
        if (!sessionService.HasSession || !sessionService.HasKnownValidAccess) return null;
        var context = CaptureContext(destinationSlug);
        var stopwatch = Stopwatch.StartNew();
        var currentUserId = sessionService.CurrentUserId;
        var currentTripId = sessionService.CurrentTripId;
        var cacheScope = NormalizeCacheScope(destinationSlug);
        if (_current is not null
            && _currentAccess == context.Access
            && _currentLocale == Locale
            && _currentUserId == currentUserId
            && _currentTripId == currentTripId
            && _currentSavedAt.HasValue
            && IsScopeMatch(cacheScope, _current.Destination.Slug))
        {
            stopwatch.Stop();
            logger.LogInformation(
                "Mobile discover memory cache hit in {ElapsedMs}ms. Scope={CacheScope}.",
                stopwatch.Elapsed.TotalMilliseconds,
                cacheScope);
            return await ProjectAsync(_current, _currentSavedAt.Value, context, cancellationToken).ConfigureAwait(false);
        }

        var cached = await offlineCacheService.GetAsync<MobileDiscoverDto>(
            GetCacheKey(currentUserId, currentTripId, cacheScope),
            maxAge: null,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        stopwatch.Stop();

        logger.LogInformation(
            "Mobile discover disk cache {CacheResult} in {ElapsedMs}ms. Scope={CacheScope}.",
            cached is null ? "miss" : "hit",
            stopwatch.Elapsed.TotalMilliseconds,
            cacheScope);

        if (!IsCurrent(context)) return null;
        if (cached is not null)
        {
            var normalized = MobilePayloadNormalizer.Normalize(cached.Value);
            if (normalized is null)
            {
                logger.LogWarning("Mobile discover disk cache ignored because it is incomplete. Scope={CacheScope}.", cacheScope);
                return null;
            }

            _current = normalized;
            _currentAccess = context.Access;
            _currentLocale = Locale;
            _currentSavedAt = cached.SavedAt;
            _currentUserId = currentUserId;
            _currentTripId = currentTripId;
            return await ProjectAsync(normalized, cached.SavedAt, context, cancellationToken).ConfigureAwait(false);
        }

        return cached;
    }

    private async Task<OfflineCacheResult<MobileDiscoverDto>?> ProjectAsync(
        MobileDiscoverDto value, DateTimeOffset savedAt, CacheContext context, CancellationToken ct)
    {
        // Discover contains places, not grants. Recheck against the active bootstrap
        // before reusing a downloaded selection, including after a restart.
        var cached = bootstrap is null ? null : await bootstrap.GetCachedAsync(cancellationToken: ct).ConfigureAwait(false);
        if (!IsCurrent(context)) return null;
        var grants = cached?.Value.Destination.Id == value.Destination.Id
            ? CatalogAccess.Active(sessionService, cached.Value.Entitlements, DateTimeOffset.UtcNow) : null;
        return new(value with { Recommendations = value.Recommendations.Where(p => CatalogAccess.Allows(grants, p)).ToArray() }, savedAt);
    }

    public async Task<MobileDiscoverDto?> RefreshAsync(
        string token,
        string? destinationSlug = null,
        CancellationToken cancellationToken = default)
    {
        var result = await RefreshResultAsync(token, destinationSlug, cancellationToken).ConfigureAwait(false);
        return result.Value;
    }

    public async Task<ApiCallResult<MobileDiscoverDto>> RefreshResultAsync(
        string token,
        string? destinationSlug = null,
        CancellationToken cancellationToken = default)
    {
        var context = CaptureContext(destinationSlug);
        return await _refresh.RunAsync(
            context.Key,
            ct => RefreshCoreAsync(token, destinationSlug, context, ct),
            cancellationToken,
            () => logger.LogInformation("Mobile discover refresh joined existing in-flight request.")).ConfigureAwait(false);
    }

    private async Task<ApiCallResult<MobileDiscoverDto>> RefreshCoreAsync(
        string token,
        string? destinationSlug,
        CacheContext context,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = await apiClient.GetMobileDiscoverResultAsync(token, destinationSlug, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess || result.Value is not { } discover)
        {
            if (IsCurrent(context))
                await CatalogAccess.RecordFailureAsync(sessionService, context.UserId, context.TripId,
                    context.ContextVersion, token, result.Status).ConfigureAwait(false);
            stopwatch.Stop();
            logger.LogWarning(
                "Mobile discover refresh returned no data after {ElapsedMs}ms.",
                stopwatch.Elapsed.TotalMilliseconds);
            return result;
        }

        var savedAt = DateTimeOffset.UtcNow;
        if (!IsCurrent(context))
        {
            logger.LogInformation("Discarded mobile discover response because the session context changed.");
            return ApiCallResult<MobileDiscoverDto>.TransientFailure();
        }

        var currentUserId = context.UserId;
        var requestedCacheScope = NormalizeCacheScope(destinationSlug);
        var destinationCacheScope = NormalizeCacheScope(discover.Destination.Slug);
        var requestedCacheKey = GetCacheKey(currentUserId, context.TripId, requestedCacheScope);
        var destinationCacheKey = GetCacheKey(currentUserId, context.TripId, destinationCacheScope);

        _current = discover;
        _currentAccess = context.Access;
        _invalidated = false;
        _currentSavedAt = savedAt;
        _currentUserId = currentUserId;
        _currentTripId = context.TripId;
        _currentLocale = context.Locale;
        var metadata = await syncStateStore.CreateCacheMetadataAsync(
            "catalog",
            $"downloaded:{savedAt.UtcTicks}",
            discover.Destination.Id,
            discover.Destination.Slug,
            cancellationToken).ConfigureAwait(false);

        await offlineCacheService.SaveAsync(
            requestedCacheKey,
            discover,
            metadata,
            cancellationToken).ConfigureAwait(false);
        if (!string.Equals(requestedCacheScope, destinationCacheScope, StringComparison.Ordinal))
        {
            await offlineCacheService.SaveAsync(
                destinationCacheKey,
                discover,
                metadata,
                cancellationToken).ConfigureAwait(false);
        }
        if (!IsCurrent(context)) return ApiCallResult<MobileDiscoverDto>.TransientFailure();
        stopwatch.Stop();

        logger.LogInformation(
            "Mobile discover refreshed and cached in {ElapsedMs}ms. Scope={CacheScope}; Recommendations={RecommendationCount}.",
            stopwatch.Elapsed.TotalMilliseconds,
            destinationCacheScope,
            discover.Recommendations.Count);

        var projected = await ProjectAsync(discover, savedAt, context, cancellationToken).ConfigureAwait(false);
        return projected is null ? ApiCallResult<MobileDiscoverDto>.TransientFailure() : result with { Value = projected.Value };
    }

    public bool HasFreshSnapshot(string? destinationSlug = null, TimeSpan? maxAge = null)
    {
        if (!sessionService.HasSession || !sessionService.HasKnownValidAccess) return false;
        var currentUserId = sessionService.CurrentUserId;
        var cacheScope = NormalizeCacheScope(destinationSlug);
        return _current is not null
            && _currentAccess == sessionService.CatalogCachePrefix
            && CatalogAccess.Denial(currentUserId, sessionService.CurrentTripId).Length == 0
            && _currentLocale == Locale
            && _currentUserId == currentUserId
            && _currentTripId == sessionService.CurrentTripId
            && CacheFreshness.IsFresh(_currentSavedAt, maxAge ?? FreshSnapshotLifetime)
            && !_invalidated
            && IsScopeMatch(cacheScope, _current.Destination.Slug);
    }

    public void Invalidate()
    {
        CancelActiveRefresh();
        Interlocked.Increment(ref _generation);
        _invalidated = true;
    }

    public async Task ClearUserCacheAsync(Guid? userId, CancellationToken cancellationToken = default)
    {
        if (_currentUserId == userId)
        {
            _current = null;
            _currentSavedAt = null;
            _currentUserId = null;
            _currentTripId = null;
            _currentLocale = null;
            _invalidated = false;
            Interlocked.Increment(ref _generation);
        }

        await offlineCacheService.DeleteByPrefixAndSuffixAsync(
            "mobile-discover-",
            GetCacheKeySuffix(userId)).ConfigureAwait(false);
    }

    private string GetCacheKey(Guid? userId, Guid? tripId, string cacheScope)
    {
        return $"mobile-discover-{sessionService.CatalogCachePrefix}{cacheScope}-trip-{tripId?.ToString() ?? "auto"}{GetCacheKeySuffix(userId)}";
    }

    private static string GetCacheKeySuffix(Guid? userId) =>
        $"-{userId?.ToString() ?? "anonymous"}";

    private static string NormalizeCacheScope(string? destinationSlug)
    {
        if (string.IsNullOrWhiteSpace(destinationSlug))
        {
            return "auto";
        }

        return destinationSlug.Trim().ToLowerInvariant();
    }

    private static bool IsScopeMatch(string requestedScope, string destinationSlug)
    {
        return requestedScope == "auto"
            || string.Equals(NormalizeCacheScope(destinationSlug), requestedScope, StringComparison.Ordinal);
    }

    private CacheContext CaptureContext(string? destinationSlug)
    {
        var userId = sessionService.CurrentUserId;
        var tripId = sessionService.CurrentTripId;
        var locale = Locale;
        var scope = NormalizeCacheScope(destinationSlug);
        var contextVersion = sessionService.ContextVersion;
        var generation = Interlocked.Read(ref _generation);
        var access = sessionService.CatalogCachePrefix;
        return new CacheContext(userId, tripId, locale, contextVersion, generation, access, $"{contextVersion}:{generation}:{userId}:{tripId}:{locale}:{access}:{scope}");
    }

    private bool IsCurrent(CacheContext context) =>
        sessionService.HasSession && sessionService.HasKnownValidAccess && context.Access == sessionService.CatalogCachePrefix
        && context.UserId == sessionService.CurrentUserId
        && context.TripId == sessionService.CurrentTripId
        && context.ContextVersion == sessionService.ContextVersion
        && context.Generation == Interlocked.Read(ref _generation)
        && string.Equals(context.Locale, Locale, StringComparison.Ordinal);

    private void CancelActiveRefresh() => _refresh.Cancel();

    private sealed record CacheContext(Guid? UserId, Guid? TripId, string Locale, long ContextVersion, long Generation,
        string Access, string Key);
}
