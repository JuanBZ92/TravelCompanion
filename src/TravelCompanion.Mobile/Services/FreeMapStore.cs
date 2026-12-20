using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed class FreeMapStore(
    TravelCompanionApiClient apiClient,
    OfflineCacheService offlineCacheService,
    MobileSyncStateStore syncStateStore,
    AuthSessionService sessionService)
{
    private const string Prefix = "free-map-v3-";
    private readonly SemaphoreSlim _cacheGate = new(1, 1);
    private CancellationTokenSource _cacheLifetime = new();
    private readonly object _requestLock = new();
    private readonly Dictionary<string, Task<object?>> _requests = [];
    private long _generation;
    private string? _memoryScope;
    private OfflineCacheResult<IReadOnlyList<FreeMapCityDto>>? _cities;
    private OfflineCacheResult<FreeMapPreviewDto>? _city;
    // Keep only small summaries for other cities. An older response finishing last
    // must not evict the selected city's freshness or trigger another download.
    private readonly ConcurrentDictionary<string, (DateTimeOffset SavedAt, int Free, int Pass)> _summaries = new();

    // Quotas and itinerary revisions do not change catalog identity.
    public string ContextKey => $"{sessionService.HasSession}-{sessionService.CurrentUserId:N}-{sessionService.CurrentTripId:N}-{sessionService.AccessMode}-{sessionService.ExperienceMode}-{CultureInfo.CurrentUICulture.TwoLetterISOLanguageName}";
    public long Generation => Interlocked.Read(ref _generation);
    internal event Action<long>? AccessDenied;
    internal event Action<long>? CatalogInvalidated;

    public bool HasFreshSnapshot(string citySlug) => sessionService.HasSession && sessionService.HasKnownValidAccess
        && _memoryScope == ContextKey && _summaries.TryGetValue(citySlug, out var summary)
        && DateTimeOffset.UtcNow - summary.SavedAt < TimeSpan.FromMinutes(5);

    public (int Free, int Pass)? KnownCounts(string slug) =>
        sessionService.HasSession && sessionService.HasKnownValidAccess && _memoryScope == ContextKey
        && _summaries.TryGetValue(slug, out var summary) ? (summary.Free, summary.Pass) : null;

    public Task<OfflineCacheResult<IReadOnlyList<FreeMapCityDto>>?> GetCachedCitiesAsync(CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<FreeMapCityDto>>("cities", cancellationToken);

    public Task<OfflineCacheResult<FreeMapPreviewDto>?> GetCachedCityAsync(string citySlug, CancellationToken cancellationToken = default) =>
        ReadAsync<FreeMapPreviewDto>($"city-{citySlug}", cancellationToken);

    private async Task<OfflineCacheResult<T>?> ReadAsync<T>(string resource, CancellationToken cancellationToken)
    {
        var scope = ContextKey;
        var generation = Generation;
        var sessionVersion = sessionService.ContextVersion;
        await _cacheGate.WaitAsync(cancellationToken);
        try
        {
            if (!IsCurrent(scope, generation) || sessionVersion != sessionService.ContextVersion) return null;
            ResetMemoryScope(scope);
            var memory = resource == "cities" ? (object?)_cities : _city?.Value.City.Slug == resource[5..] ? _city : null;
            if (memory is OfflineCacheResult<T> result) return result;
            using var read = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _cacheLifetime.Token);
            var cached = await offlineCacheService.GetAsync<T>($"{Prefix}{scope}-{resource}", read.Token);
            if (read.IsCancellationRequested || !IsCurrent(scope, generation) || sessionVersion != sessionService.ContextVersion) return null;
            if (cached is not null && cached.Value is FreeMapPreviewDto preview)
            {
                if (SafePreview(preview, resource[5..]) is not T safe) return null;
                cached = cached with { Value = safe };
            }
            Remember(cached);
            return cached;
        }
        catch (OperationCanceledException) when (_cacheLifetime.IsCancellationRequested && !cancellationToken.IsCancellationRequested) { return null; }
        finally { _cacheGate.Release(); }
    }

    public Task<IReadOnlyList<FreeMapCityDto>?> RefreshCitiesAsync(string token, CancellationToken cancellationToken = default) =>
        RefreshAsync("cities", ct => apiClient.GetFreeMapCitiesAsync(token, ct), cancellationToken);

    public Task<FreeMapPreviewDto?> RefreshCityAsync(string token, string citySlug, CancellationToken cancellationToken = default) =>
        RefreshAsync($"city-{citySlug}", async ct => SafePreview(
            await apiClient.GetFreeMapCityAsync(token, citySlug, ct), citySlug), cancellationToken);

    // Sanitize both network and previously persisted payloads before they can
    // reach a pin, an accessibility label, a deep link or an itinerary action.
    private static FreeMapPreviewDto? SafePreview(FreeMapPreviewDto? preview, string slug)
    {
        if (preview?.City?.Slug != slug || preview?.Markers is null) return null;
        var changed = false;
        var markers = new List<FreeMapMarkerDto>(preview.Markers.Count);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var marker in preview.Markers)
        {
            if (string.IsNullOrWhiteSpace(marker?.MarkerKey) || !keys.Add(marker.MarkerKey)
                || marker.Latitude is < -90 or > 90 || marker.Longitude is < -180 or > 180)
                return null;

            var unlocked = marker.Access == FreeMapMarkerAccess.Unlocked && marker.Recommendation is { } place
                && CatalogAccess.Allows(null, place) && place.Tags is not null && place.PackageIds is not null
                && !string.IsNullOrWhiteSpace(place.Title);
            if (unlocked || marker.Access == FreeMapMarkerAccess.Locked && marker.Recommendation is null)
                markers.Add(marker);
            else
            {
                markers.Add(marker with { Access = FreeMapMarkerAccess.Locked, Recommendation = null });
                changed = true;
            }
        }
        if (!changed) return preview;
        var free = markers.Count(marker => marker.Access == FreeMapMarkerAccess.Unlocked);
        return preview with { Markers = markers, UnlockedCount = free, LockedCount = markers.Count - free };
    }

    private async Task<T?> RefreshAsync<T>(string resource, Func<CancellationToken, Task<T?>> fetch, CancellationToken cancellationToken) where T : class
    {
        var scope = ContextKey;
        var generation = Generation;
        var sessionVersion = sessionService.ContextVersion;
        var key = $"{generation}-{sessionVersion}-{scope}-{resource}";
        Task<object?> request;
        lock (_requestLock)
        {
            if (!_requests.TryGetValue(key, out request!))
            {
                request = FetchAsync();
                _requests[key] = request;
                _ = request.ContinueWith(completed =>
                {
                    _ = completed.Exception;
                    lock (_requestLock)
                    {
                        if (_requests.GetValueOrDefault(key) == completed) _requests.Remove(key);
                    }
                }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            }
        }
        try { return (T?)await request.WaitAsync(cancellationToken); }
        finally
        {
            lock (_requestLock)
            {
                if (request.IsCompleted && _requests.GetValueOrDefault(key) == request) _requests.Remove(key);
            }
        }

        async Task<object?> FetchAsync()
        {
            // A disappearing tab cancels its wait, not a request shared by another consumer.
            T? value;
            try { value = await fetch(CancellationToken.None); }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                if (!IsCurrent(scope, generation) || sessionVersion != sessionService.ContextVersion) return null;
                if (ex.StatusCode == HttpStatusCode.Unauthorized) sessionService.ExpireIfCurrent(sessionVersion);
                await ClearAsync();
                // The original waiter may already be gone after switching cities.
                // A denial still invalidates the displayed catalog for this session.
                if (ex.StatusCode == HttpStatusCode.Forbidden) AccessDenied?.Invoke(sessionVersion);
                throw;
            }
            await _cacheGate.WaitAsync();
            try
            {
                if (value is null || !IsCurrent(scope, generation) || sessionVersion != sessionService.ContextVersion) return null;
                var lifetime = _cacheLifetime.Token;
                var metadata = await syncStateStore.CreateCacheMetadataAsync("free-catalog",
                    $"downloaded:{DateTimeOffset.UtcNow.UtcTicks}", destinationSlug: (value as FreeMapPreviewDto)?.City.Slug,
                    cancellationToken: lifetime);
                if (lifetime.IsCancellationRequested || !IsCurrent(scope, generation) || sessionVersion != sessionService.ContextVersion) return null;
                var cacheKey = $"{Prefix}{scope}-{resource}";
                await offlineCacheService.SaveAsync(cacheKey, value, metadata, lifetime);
                if (lifetime.IsCancellationRequested || !IsCurrent(scope, generation) || sessionVersion != sessionService.ContextVersion)
                {
                    await offlineCacheService.DeleteAsync(cacheKey);
                    return null;
                }
                ResetMemoryScope(scope);
                Remember(new OfflineCacheResult<T>(value, DateTimeOffset.UtcNow, metadata));
                return value;
            }
            catch (OperationCanceledException) when (_cacheLifetime.IsCancellationRequested) { return null; }
            finally { _cacheGate.Release(); }
        }
    }

    // Secure storage is shared with the other caches cleared before the map.
    internal void CancelPendingCacheAccess()
    {
        lock (_requestLock) _cacheLifetime.Cancel();
    }

    // Only a new catalog version warrants a reload. Logout and access denials
    // use ClearAsync directly and must never start another authenticated request.
    public async Task InvalidateCatalogAsync()
    {
        var scope = ContextKey;
        var generation = Generation + 1;
        await ClearAsync().ConfigureAwait(false);
        if (IsCurrent(scope, generation)) CatalogInvalidated?.Invoke(generation);
    }

    public async Task ClearAsync()
    {
        Interlocked.Increment(ref _generation);
        CancelPendingCacheAccess();
        await _cacheGate.WaitAsync();
        try
        {
            _cities = null;
            _city = null;
            _summaries.Clear();
            _memoryScope = null;
            await offlineCacheService.DeleteByPrefixAsync(Prefix, "free-map-v2-", "free-map-city-", "free-map-cities");
        }
        finally
        {
            lock (_requestLock)
            {
                _cacheLifetime.Dispose();
                _cacheLifetime = new();
            }
            _cacheGate.Release();
        }
    }

    private bool IsCurrent(string scope, long generation) => sessionService.HasSession
        && sessionService.HasKnownValidAccess && scope == ContextKey && generation == Generation;

    private void ResetMemoryScope(string scope)
    {
        if (_memoryScope == scope) return;
        _cities = null;
        _city = null;
        _summaries.Clear();
        _memoryScope = scope;
    }

    private void Remember<T>(OfflineCacheResult<T>? result)
    {
        if (result is OfflineCacheResult<IReadOnlyList<FreeMapCityDto>> cities) _cities = cities;
        if (result is OfflineCacheResult<FreeMapPreviewDto> city)
        {
            _city = city;
            _summaries[city.Value.City.Slug] = (city.SavedAt, city.Value.UnlockedCount, city.Value.LockedCount);
        }
    }
}
