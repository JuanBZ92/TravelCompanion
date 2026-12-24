using System.Diagnostics;
using Microsoft.Extensions.Logging;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed class MobileBootstrapStore(
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    OfflineCacheService offlineCacheService,
    MobileSyncStateStore syncStateStore,
    ILogger<MobileBootstrapStore> logger)
{
    private static readonly TimeSpan FreshSnapshotLifetime = TimeSpan.FromMinutes(5);
    private bool _invalidated;
    private long _generation;
    private long _lifetime;
    private MobileBootstrapDto? _current;
    private DateTimeOffset? _currentSavedAt;
    private Guid? _currentUserId;
    private Guid? _currentTripId;
    private string? _currentLocale;
    private string? _catalogScope;
    private bool MatchesAccess => sessionService.HasSession && sessionService.HasKnownValidAccess && _catalogScope == sessionService.CatalogCachePrefix;
    private static string Locale => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
    private readonly InFlightRefresh<ApiCallResult<MobileBootstrapDto>> _refresh = new();
    private readonly SemaphoreSlim _writes = new(1, 1);

    public event EventHandler<ScheduleCacheUpdatedEventArgs>? ScheduleUpdated;

    public async Task<OfflineCacheResult<MobileBootstrapDto>?> GetCachedAsync(
        string? destinationSlug = null,
        CancellationToken cancellationToken = default)
    {
        if (!sessionService.HasSession || !sessionService.HasKnownValidAccess) return null;
        var requested = CaptureContext(destinationSlug);
        await _writes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!SameScope(requested)) return null;
            var cached = await ReadCachedCoreAsync(destinationSlug, cancellationToken).ConfigureAwait(false);
            if (cached is null || !SameScope(requested) || cached.Value.Entitlements.UserId != requested.UserId) return null;
            return cached with { Value = CatalogAccess.Project(sessionService, cached.Value, DateTimeOffset.UtcNow) };
        }
        finally { _writes.Release(); }
    }

    // The agenda belongs to the trip. Only recommendations in the selected language may accompany it.
    internal async Task<(TripScheduleDto? Schedule, IReadOnlyList<RecommendationDto> Recommendations,
        DateTimeOffset SavedAt)?> GetCachedTripAsync(CancellationToken ct = default)
    {
        var scope = CaptureContext(null);
        await _writes.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!SameScope(scope) || !sessionService.HasActiveAccess || scope.UserId is not { } user) return null;
            var local = await ReadCachedCoreAsync(null, ct).ConfigureAwait(false);
            if (!IsCurrent(scope) || local is not null && local.Value.Entitlements.UserId != user) return null;
            var snapshot = local is null ? null : CatalogAccess.Project(sessionService, local.Value, DateTimeOffset.UtcNow);
            if (scope.TripId is { } trip && CatalogAccess.Denial(user, trip).Length == 0)
            {
                var other = await offlineCacheService.GetOtherLanguageAsync<MobileBootstrapDto>(
                    GetCacheKey(user, trip, "auto"), ct).ConfigureAwait(false);
                if (!IsCurrent(scope) || !sessionService.HasActiveAccess) return null;
                if (other?.Value.Entitlements?.UserId == user && other.Value.Schedule is { } saved
                    && saved.TripId == trip && (snapshot?.Schedule is null || saved.Revision > snapshot.Schedule.Revision)
                    && CatalogAccess.Denial(user, trip).Length == 0)
                {
                    // This is a read-only projection, never a fresh catalog, permission grant or sync acknowledgement.
                    _invalidated = true;
                    return (MobilePayloadNormalizer.Normalize(saved), snapshot?.Recommendations ?? [], other.SavedAt);
                }
            }
            return snapshot is null ? null : (snapshot.Schedule, snapshot.Recommendations, local!.SavedAt);
        }
        finally { _writes.Release(); }
    }

    private async Task<OfflineCacheResult<MobileBootstrapDto>?> ReadCachedCoreAsync(
        string? destinationSlug, CancellationToken cancellationToken)
    {
        var context = CaptureContext(destinationSlug);
        var stopwatch = Stopwatch.StartNew();
        var currentUserId = sessionService.CurrentUserId;
        var currentTripId = sessionService.CurrentTripId;
        var cacheScope = NormalizeCacheScope(destinationSlug);
        if (_current is not null
            && MatchesAccess && _currentLocale == Locale
            && _currentUserId == currentUserId
            && _currentTripId == currentTripId
            && _currentSavedAt.HasValue
            && IsScopeMatch(cacheScope, _current.Destination.Slug))
        {
            stopwatch.Stop();
            logger.LogInformation(
                "Mobile bootstrap memory cache hit in {ElapsedMs}ms. Scope={CacheScope}.",
                stopwatch.Elapsed.TotalMilliseconds,
                cacheScope);
            return new OfflineCacheResult<MobileBootstrapDto>(_current, _currentSavedAt.Value);
        }

        var cached = await offlineCacheService.GetAsync<MobileBootstrapDto>(
            GetCacheKey(currentUserId, currentTripId, cacheScope),
            maxAge: null,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        stopwatch.Stop();

        logger.LogInformation(
            "Mobile bootstrap disk cache {CacheResult} in {ElapsedMs}ms. Scope={CacheScope}.",
            cached is null ? "miss" : "hit",
            stopwatch.Elapsed.TotalMilliseconds,
            cacheScope);

        if (!IsCurrent(context)) return null;
        if (cached is not null)
        {
            var normalized = MobilePayloadNormalizer.Normalize(cached.Value);
            if (normalized is null)
            {
                logger.LogWarning("Mobile bootstrap disk cache ignored because it is incomplete. Scope={CacheScope}.", cacheScope);
                return null;
            }

            _catalogScope = sessionService.CatalogCachePrefix;
            _current = normalized;
            _currentLocale = Locale;
            _currentSavedAt = cached.SavedAt;
            _currentUserId = currentUserId;
            _currentTripId = currentTripId;
            return new OfflineCacheResult<MobileBootstrapDto>(normalized, cached.SavedAt);
        }

        return cached;
    }

    public async Task<MobileBootstrapDto?> RefreshAsync(
        string token,
        string? destinationSlug = null,
        CancellationToken cancellationToken = default)
    {
        var result = await RefreshResultAsync(token, destinationSlug, cancellationToken).ConfigureAwait(false);
        return result.Value;
    }

    public async Task<ApiCallResult<MobileBootstrapDto>> RefreshResultAsync(
        string token,
        string? destinationSlug = null,
        CancellationToken cancellationToken = default)
    {
        var context = CaptureContext(destinationSlug);
        return await _refresh.RunAsync(
            context.Key,
            ct => RefreshCoreAsync(token, destinationSlug, context, ct),
            cancellationToken,
            () => logger.LogInformation("Mobile bootstrap refresh joined existing in-flight request.")).ConfigureAwait(false);
    }

    private async Task<ApiCallResult<MobileBootstrapDto>> RefreshCoreAsync(
        string token,
        string? destinationSlug,
        CacheContext context,
        CancellationToken cancellationToken)
    {
#if ANDROID || IOS
        using var measurement = MobileOperationMeasurement.Start("bootstrap_refresh_measured");
#endif
        var stopwatch = Stopwatch.StartNew();
        var observedDenial = CatalogAccess.Denial(context.UserId, context.TripId);
        var result = await apiClient.GetMobileBootstrapResultAsync(token, destinationSlug, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess || result.Value is not { } bootstrap)
        {
            if (IsCurrent(context))
                await CatalogAccess.RecordFailureAsync(sessionService, context.UserId, context.TripId,
                    context.ContextVersion, token, result.Status).ConfigureAwait(false);
            stopwatch.Stop();
            logger.LogWarning(
                "Mobile bootstrap refresh returned no data after {ElapsedMs}ms.",
                stopwatch.Elapsed.TotalMilliseconds);
            return result;
        }

        if (!IsCurrent(context) || bootstrap.Entitlements.UserId != context.UserId
            || context.TripId.HasValue && bootstrap.Schedule is { } schedule && schedule.TripId != context.TripId)
        {
            logger.LogInformation("Discarded mobile bootstrap response outside the active session.");
            return ApiCallResult<MobileBootstrapDto>.TransientFailure();
        }

        var destinationCacheScope = NormalizeCacheScope(bootstrap.Destination.Slug);

        if (!bootstrap.CatalogAvailable)
        {
            // Recover only places from the same signed-in scope, never an old itinerary or permissions.
            var cached = await GetCachedAsync(destinationSlug, cancellationToken).ConfigureAwait(false);
            if (!IsCurrent(context) || !sessionService.HasKnownValidAccess)
                return ApiCallResult<MobileBootstrapDto>.TransientFailure();
            if (cached?.Value.Destination.Id == bootstrap.Destination.Id)
            {
                var active = CatalogAccess.Active(sessionService, bootstrap.Entitlements, DateTimeOffset.UtcNow);
                bootstrap = bootstrap with { Recommendations = cached.Value.Recommendations.Where(p => CatalogAccess.Allows(active, p)).ToArray() };
            }
        }
        await _writes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!IsCurrent(context) || IsOlder(bootstrap.Schedule)
                || await SaveLockedAsync(bootstrap, context, cancellationToken, destinationSlug).ConfigureAwait(false) is null)
                return ApiCallResult<MobileBootstrapDto>.TransientFailure();
            if (bootstrap.Schedule is { } complete && complete.TripId == context.TripId)
                await ClearPendingAsync(context, complete.Revision, cancellationToken).ConfigureAwait(false);
            if (bootstrap.CatalogAvailable && SameScope(context) && context.CatalogScope.Length == 0)
                CatalogAccess.Restore(context.UserId, context.TripId, observedDenial);
        }
        finally { _writes.Release(); }
        stopwatch.Stop();

        logger.LogInformation(
            "Mobile bootstrap refreshed and cached in {ElapsedMs}ms. Scope={CacheScope}; Recommendations={RecommendationCount}; Packages={PackageCount}; HasSchedule={HasSchedule}.",
            stopwatch.Elapsed.TotalMilliseconds,
            destinationCacheScope,
            bootstrap.Recommendations.Count,
            bootstrap.Packages.Count,
            bootstrap.Schedule is not null);

        return ApiCallResult<MobileBootstrapDto>.Success(CatalogAccess.Project(sessionService, bootstrap, DateTimeOffset.UtcNow));
    }

    public bool HasFreshSnapshot(string? destinationSlug = null, TimeSpan? maxAge = null)
    {
        var currentUserId = sessionService.CurrentUserId;
        var currentTripId = sessionService.CurrentTripId;
        var cacheScope = NormalizeCacheScope(destinationSlug);
        return _current is not null
            && CatalogAccess.Denial(currentUserId, currentTripId).Length == 0
            && MatchesAccess && _currentLocale == Locale
            && _currentUserId == currentUserId
            && _currentTripId == currentTripId
            && CacheFreshness.IsFresh(_currentSavedAt, maxAge ?? FreshSnapshotLifetime)
            && _current.CatalogAvailable && !_invalidated
            && IsScopeMatch(cacheScope, _current.Destination.Slug);
    }

    public void Invalidate()
    {
        Interlocked.Increment(ref _lifetime);
        InvalidateRefresh();
        _invalidated = true;
    }

    internal UserEntitlementsDto? CurrentEntitlements => MatchesAccess && _currentLocale == Locale && _currentUserId == sessionService.CurrentUserId
        && _currentTripId == sessionService.CurrentTripId ? _current?.Entitlements : null;

    private void InvalidateRefresh()
    {
        Interlocked.Increment(ref _generation);
        CancelActiveRefresh();
    }

    public Task<bool> ApplyDiscoverAsync(MobileDiscoverDto discover, CancellationToken cancellationToken = default) =>
        ApplyCatalogCoreAsync(discover, null, cancellationToken);

    public Task<bool> ApplyCatalogAsync(MobileDiscoverDto discover, IReadOnlyList<TravelPackageDto> packages,
        CancellationToken cancellationToken = default) =>
        ApplyCatalogCoreAsync(discover, packages, cancellationToken);

    private Task<bool> ApplyCatalogCoreAsync(MobileDiscoverDto discover, IReadOnlyList<TravelPackageDto>? packages,
        CancellationToken ct) =>
        ChangeCurrentAsync(current => current.Destination.Id != discover.Destination.Id ? null : current with
        {
            Destination = discover.Destination,
            CatalogAvailable = true,
            Recommendations = discover.Recommendations,
            Packages = packages ?? current.Packages
        }, ct);

    // A gap can be invisible to the ETag and to both snapshot revision numbers after a restart.
    private static string PendingKey(CacheContext context) =>
        $"mobile-bootstrap-pending-{context.CatalogScope}trip-{context.TripId}-{context.UserId}";

    // The server already committed. A local failure requires a read, never another POST.
    public async Task ApplyConfirmedAsync(long contextVersion, int? revision, Func<Task<bool>>? apply)
    {
        var context = CaptureContext(null);
        if (context.ContextVersion != contextVersion || !SameScope(context)) return;
        var applied = false;
        try
        {
            applied = apply is not null && await apply().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            logger.LogWarning("Confirmed itinerary change needs a refresh ({ErrorType}).", error.GetType().Name);
        }

        await _writes.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!SameScope(context)) return;
            if (!applied || !revision.HasValue)
            {
                await MarkPendingAsync(context, revision ?? 0).ConfigureAwait(false);
                return;
            }
            if (_current?.Schedule is { } current && current.TripId == context.TripId
                && current.Revision == revision && await offlineCacheService
                    .GetAsync<int>(PendingKey(context), CancellationToken.None).ConfigureAwait(false) is null
                && SameScope(context))
                await syncStateStore.AcknowledgeItineraryVersionAsync(revision.Value, contextVersion).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _invalidated = true;
            logger.LogWarning("Local itinerary acknowledgement unavailable ({ErrorType}).", error.GetType().Name);
        }
        finally { _writes.Release(); }
    }

    private async Task MarkPendingAsync(CacheContext context, int revision)
    {
        if (!SameScope(context) || context.TripId is null) return;
        _invalidated = true;
        var key = PendingKey(context);
        var previous = await offlineCacheService.GetAsync<int>(key, CancellationToken.None).ConfigureAwait(false);
        if (SameScope(context) && (previous is null || previous.Value < revision))
            await offlineCacheService.SaveAsync(key, revision, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task ClearPendingAsync(CacheContext context, int revision, CancellationToken ct)
    {
        var key = PendingKey(context);
        var pending = await offlineCacheService.GetAsync<int>(key, ct).ConfigureAwait(false);
        if (pending is not null && pending.Value <= revision && IsCurrent(context))
            await offlineCacheService.DeleteAsync(key).ConfigureAwait(false);
    }

    internal async Task<bool> NeedsItineraryAsync(MobileSyncStateDto state, CancellationToken ct)
    {
        var context = CaptureContext(state.DestinationSlug);
        if (state.TripId is null || state.TripId != context.TripId) return false;
        await _writes.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!SameScope(context)) return false;
            var copies = GetCopies(context, null, state.DestinationSlug);
            var pending = await offlineCacheService.GetAsync<int>(PendingKey(context), ct).ConfigureAwait(false);
            return (pending is not null || await copies.NeedsItineraryAsync(offlineCacheService, state, ct).ConfigureAwait(false))
                && SameScope(context);
        }
        finally { _writes.Release(); }
    }

    internal async Task RefreshItineraryAsync(string token, MobileSyncStateDto state, CancellationToken ct)
    {
        var context = CaptureContext(null);
        if (state.TripId is null || state.TripId != context.TripId || !IsCurrent(context)) return;
        // Warm the destination copy after a restart. A missing schedule needs a full bootstrap.
        var cached = await GetCachedAsync(state.DestinationSlug, ct).ConfigureAwait(false)
            ?? await GetCachedAsync(cancellationToken: ct).ConfigureAwait(false);
        if (!IsCurrent(context)) return;
        if (sessionService.IsFreeMapPreview || cached?.Value.Schedule?.TripId != state.TripId
            || cached.Value.Destination.Id != state.DestinationId
            || NormalizeCacheScope(cached.Value.Destination.Slug) != NormalizeCacheScope(state.DestinationSlug))
        {
            var refreshed = await RefreshAsync(token, cancellationToken: ct).ConfigureAwait(false);
            if (IsCurrent(context) && refreshed?.Schedule is { } updated && updated.TripId == state.TripId
                && _currentSavedAt is { } savedAt)
                NotifyScheduleUpdated(context, updated, savedAt);
            return;
        }

        var schedule = await apiClient.GetScheduleAsync(token, ct).ConfigureAwait(false);
        if (IsCurrent(context) && schedule is not null && schedule.TripId == state.TripId
            && schedule.Revision >= state.ItineraryVersion)
            await ReplaceScheduleAsync(schedule, ct).ConfigureAwait(false);
    }

    public Task<bool> ReplaceScheduleAsync(TripScheduleDto schedule, CancellationToken cancellationToken = default) =>
        ApplySnapshotAsync(schedule, false, cancellationToken);

    public Task<bool> RebindTripAsync(TripScheduleDto schedule, CancellationToken cancellationToken = default) =>
        ApplySnapshotAsync(schedule, true, cancellationToken);

    private Task<bool> ApplySnapshotAsync(TripScheduleDto schedule, bool rebind, CancellationToken ct) =>
        ChangeCurrentAsync(current => schedule.TripId != sessionService.CurrentTripId || IsOlder(schedule)
            || !rebind && current.Schedule?.TripId != schedule.TripId
                ? null : current with { Schedule = schedule }, ct, canonical: true, rebind: rebind);

    private bool IsOlder(TripScheduleDto? incoming) =>
        incoming is not null && MatchesAccess && _currentUserId == sessionService.CurrentUserId
        && _currentLocale == Locale && _current?.Schedule is { } current
        && current.TripId == incoming.TripId && current.Revision > incoming.Revision;

    public Task<bool> RemoveScheduleItemAsync(Guid itemId, int revision, CancellationToken cancellationToken = default) =>
        ApplyDeltaAsync([], itemId, revision, cancellationToken);

    public Task<bool> UpsertScheduleItemAsync(ScheduleItemDto item, int? revision = null,
        CancellationToken cancellationToken = default) =>
        UpsertScheduleItemsAsync([item], revision, cancellationToken);

    public Task<bool> UpsertScheduleItemsAsync(IReadOnlyList<ScheduleItemDto> updatedItems, int? revision = null,
        CancellationToken cancellationToken = default) =>
        ApplyDeltaAsync(updatedItems, null, revision, cancellationToken);

    internal Task<bool> ApplyConfirmedBatchAsync(IReadOnlyList<ScheduleItemDto> items, IReadOnlyList<int> revisions)
    {
        if (items.Count == 0 || revisions.Count != items.Count) return Task.FromResult(false);
        for (var i = 1; i < revisions.Count; i++)
            if (revisions[i] != revisions[i - 1] + 1) return Task.FromResult(false);
        return ApplyDeltaAsync(items, null, revisions[^1], CancellationToken.None, revisions.Count);
    }

    private Task<bool> ApplyDeltaAsync(IReadOnlyList<ScheduleItemDto> updates, Guid? removed, int? revision,
        CancellationToken ct, int advances = 1) =>
        ChangeCurrentAsync(current =>
        {
            var schedule = current.Schedule;
            if (schedule is null || schedule.TripId != sessionService.CurrentTripId || revision is null
                || updates.Count == 0 && removed is null) return null;

            // A replay cannot fill an unknown gap. Only accept duplicates with identical content.
            if (revision == schedule.Revision)
                return updates.All(item => schedule.Items.Contains(item))
                    && !schedule.Items.Any(item => item.Id == removed) ? current : null;
            if (revision != schedule.Revision + advances) return null;

            var ids = updates.Select(item => item.Id).ToHashSet();
            if (ids.Count != updates.Count) return null;
            var items = schedule.Items.Where(item => item.Id != removed && !ids.Contains(item.Id))
                .Concat(updates).OrderBy(item => item.Date).ThenBy(item => item.StartsAt).ToList();
            return current with
            {
                Schedule = schedule with
                {
                    Items = items, Revision = revision.Value,
                    DayReviews = ScheduleReviewAnalyzer.Analyze(items, schedule.StartsOn, schedule.EndsOn)
                }
            };
        }, ct, deltaRevision: revision ?? 0);

    // Serialize the read/compose/write, not just the two writes. Queued local changes share
    // the same lifetime even though each one invalidates older network responses.
    private async Task<bool> ChangeCurrentAsync(Func<MobileBootstrapDto, MobileBootstrapDto?> compose,
        CancellationToken ct, int? deltaRevision = null, bool canonical = false, bool rebind = false)
    {
        var requested = CaptureContext(null);
        MobileBootstrapDto? updated;
        DateTimeOffset? saved;
        await _writes.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!SameScope(requested)) return false;
            updated = _current is not null && _currentUserId == requested.UserId && _currentLocale == requested.Locale
                && (rebind || _currentTripId == requested.TripId) && MatchesAccess ? compose(_current) : null;
            if (updated is null)
            {
                if (deltaRevision.HasValue)
                    await MarkPendingAsync(requested, deltaRevision.Value).ConfigureAwait(false);
                return false;
            }

            InvalidateRefresh();
            var context = requested with { Generation = Interlocked.Read(ref _generation) };
            saved = await SaveLockedAsync(updated, context, ct).ConfigureAwait(false);
            if (!saved.HasValue) return false;
            if (canonical && updated.Schedule is { } schedule)
                await ClearPendingAsync(context, schedule.Revision, ct).ConfigureAwait(false);
        }
        finally { _writes.Release(); }

        if ((canonical || deltaRevision.HasValue) && updated.Schedule is { } applied && SameScope(requested))
            NotifyScheduleUpdated(requested, applied, saved.Value);
        return SameScope(requested);
    }

    private void NotifyScheduleUpdated(CacheContext context, TripScheduleDto schedule, DateTimeOffset savedAt)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            // Catalog-only writes advance the refresh generation but retain this schedule.
            if (SameScope(context) && ReferenceEquals(_current?.Schedule, schedule))
                ScheduleUpdated?.Invoke(this, new ScheduleCacheUpdatedEventArgs(schedule, savedAt));
        });
    }

    private MobileBootstrapCopies GetCopies(CacheContext context, string? requestedSlug, string? destinationSlug) =>
        new(GetCacheKey(context.UserId, context.TripId, NormalizeCacheScope(requestedSlug)),
            GetCacheKey(context.UserId, context.TripId, NormalizeCacheScope(destinationSlug)));

    private async Task<DateTimeOffset?> SaveLockedAsync(MobileBootstrapDto updated, CacheContext context,
        CancellationToken cancellationToken, string? requestedSlug = null)
    {
        if (!IsCurrent(context)) return null;
        var copies = GetCopies(context, requestedSlug, updated.Destination.Slug);
        var metadata = await CreateMetadataAsync(updated, cancellationToken).ConfigureAwait(false);
        if (!await copies.SaveAsync(offlineCacheService, updated, metadata, () => IsCurrent(context), cancellationToken)
            .ConfigureAwait(false)) return null;

        _catalogScope = context.CatalogScope;
        _current = updated;
        _currentSavedAt = DateTimeOffset.UtcNow;
        _invalidated = false;
        _currentLocale = context.Locale;
        _currentUserId = context.UserId;
        _currentTripId = context.TripId;
        return _currentSavedAt;
    }

    public async Task ClearUserCacheAsync(Guid? userId, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _lifetime);
        InvalidateRefresh();
        await _writes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_currentUserId == userId)
            {
                _current = null;
                _currentSavedAt = null;
                _currentUserId = null;
                _currentTripId = null;
                _invalidated = false;
            }

            await offlineCacheService.DeleteByPrefixAndSuffixAsync(
                "mobile-bootstrap-", GetCacheKeySuffix(userId)).ConfigureAwait(false);
        }
        finally { _writes.Release(); }
    }

    private string GetCacheKey(Guid? userId, Guid? tripId, string cacheScope)
    {
        return $"mobile-bootstrap-{sessionService.CatalogCachePrefix}{cacheScope}-trip-{tripId?.ToString() ?? "auto"}{GetCacheKeySuffix(userId)}";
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
        return new CacheContext(userId, tripId, locale, contextVersion, generation,
            Interlocked.Read(ref _lifetime), sessionService.CatalogCachePrefix, $"{contextVersion}:{generation}:{userId}:{tripId}:{locale}:{scope}");
    }

    private bool IsCurrent(CacheContext context) =>
        context.Generation == Interlocked.Read(ref _generation) && SameScope(context);

    private bool SameScope(CacheContext context) =>
        sessionService.HasSession && sessionService.HasKnownValidAccess && context.UserId == sessionService.CurrentUserId
        && context.TripId == sessionService.CurrentTripId
        && context.ContextVersion == sessionService.ContextVersion
        && context.Lifetime == Interlocked.Read(ref _lifetime) && context.CatalogScope == sessionService.CatalogCachePrefix
        && string.Equals(context.Locale, Locale, StringComparison.Ordinal);

    private void CancelActiveRefresh() => _refresh.Cancel();

    private Task<OfflineCacheMetadata> CreateMetadataAsync(
        MobileBootstrapDto bootstrap,
        CancellationToken cancellationToken) =>
        syncStateStore.CreateCacheMetadataAsync(
            "bootstrap",
            $"itinerary:{bootstrap.Schedule?.Revision ?? 0}",
            bootstrap.Destination.Id,
            bootstrap.Destination.Slug,
            cancellationToken);

    private sealed record CacheContext(Guid? UserId, Guid? TripId, string Locale, long ContextVersion, long Generation,
        long Lifetime, string CatalogScope, string Key);
}

public sealed record ScheduleCacheUpdatedEventArgs(
    TripScheduleDto Schedule,
    DateTimeOffset SavedAt);
