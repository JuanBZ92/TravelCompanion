using Microsoft.Extensions.Logging;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed class BuilderTripStore(
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    OfflineCacheService offlineCacheService,
    MobileSyncStateStore syncStateStore,
    ILogger<BuilderTripStore> logger)
{
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private readonly SemaphoreSlim _writes = new(1, 1);
    private BuilderTripSetupDto? _current;
    private long _contextVersion = -1;

    public async Task<BuilderTripSetupDto?> GetAsync(
        string token,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default) =>
        (await ReadAsync(token, forceRefresh, cancellationToken).ConfigureAwait(false)).Setup;

    // The setup editor needs to distinguish an offline draft from an authoritative access/revision check.
    internal async Task<(BuilderTripSetupDto? Setup, bool Verified)> ReadAsync(
        string token, bool forceRefresh, CancellationToken cancellationToken)
    {
        if (!sessionService.HasKnownValidAccess) return default;
        var contextVersion = sessionService.ContextVersion;
        if (!forceRefresh && _current is not null && _contextVersion == contextVersion) return (_current, false);

        await _loadLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (contextVersion != sessionService.ContextVersion) return default;
            if (!forceRefresh && _current is not null && _contextVersion == contextVersion) return (_current, false);
            var key = GetCacheKey();
            // On a cold edit, keep a local fallback for transport failures, but
            // still verify the revision before displaying the editable setup.
            if (!forceRefresh || _contextVersion != contextVersion)
            {
                var cached = await offlineCacheService.GetAsync<BuilderTripSetupDto>(key, cancellationToken).ConfigureAwait(false);
                if (contextVersion != sessionService.ContextVersion) return default;
                if (cached is not null && _contextVersion != contextVersion)
                {
                    _current = cached.Value;
                    _contextVersion = contextVersion;
                }
                if (!forceRefresh && _contextVersion == contextVersion) return (_current, false);
            }

            var setup = await apiClient.GetBuilderTripSetupAsync(token, cancellationToken).ConfigureAwait(false);
            if (setup is null || contextVersion != sessionService.ContextVersion) return default;
            await SaveAsync(setup, cancellationToken).ConfigureAwait(false);
            return _contextVersion == contextVersion && contextVersion == sessionService.ContextVersion
                ? (_current, ReferenceEquals(_current, setup)) : default;
        }
        catch (HttpRequestException exception) when (exception.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
        {
            return default;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
        {
            logger.LogInformation("Builder setup cache kept after transient failure ({ErrorType}).", exception.GetType().Name);
            return _contextVersion == contextVersion && contextVersion == sessionService.ContextVersion ? (_current, false) : default;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    public async Task SaveAsync(BuilderTripSetupDto setup, CancellationToken cancellationToken = default)
    {
        var version = sessionService.ContextVersion;
        var key = GetCacheKey();
        await _writes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (version != sessionService.ContextVersion || key != GetCacheKey()) return;
            if (_contextVersion == version && _current is { } current
                && current.TripId == setup.TripId && current.Revision > setup.Revision) return;
            _current = setup;
            _contextVersion = version;
            var metadata = await syncStateStore.CreateCacheMetadataAsync(
                "itinerary",
                setup.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
                destinationSlug: setup.Destination,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (version == sessionService.ContextVersion && ReferenceEquals(_current, setup))
                await offlineCacheService.SaveAsync(key, setup, metadata, cancellationToken).ConfigureAwait(false);
        }
        finally { _writes.Release(); }
    }

    public async Task UpdateRevisionAsync(int revision, CancellationToken cancellationToken = default)
    {
        if (_current is not { TripId: { } trip } current || trip != sessionService.CurrentTripId
            || _contextVersion != sessionService.ContextVersion || revision <= current.Revision) return;
        await SaveAsync(current with { Revision = revision, Schedule = null }, cancellationToken).ConfigureAwait(false);
    }

    public async Task ClearAsync()
    {
        _current = null;
        _contextVersion = -1;
        await offlineCacheService.DeleteByPrefixAndSuffixAsync(
            "builder-trip-v1-",
            $"-{sessionService.CurrentUserId?.ToString() ?? "anonymous"}").ConfigureAwait(false);
    }

    private string GetCacheKey() =>
        $"builder-trip-v1-{System.Globalization.CultureInfo.CurrentUICulture.Name}-trip-{sessionService.CurrentTripId?.ToString() ?? "auto"}-{sessionService.CurrentUserId?.ToString() ?? "anonymous"}";
}
