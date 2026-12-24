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

    internal event EventHandler? SetupChanged;

    // A cached itinerary can outlive the trial that created it. The editor must never
    // apply that trial's permissions to a newly confirmed pass.
    private BuilderTripSetupDto ForCurrentAccess(BuilderTripSetupDto setup) =>
        sessionService.AccessMode == TravelCompanion.Shared.SessionAccessMode.Builder && setup.TrialAccess?.IsTrial == true
            ? setup with { TrialAccess = null } : setup;

    // A confirmed edit can update an already visible agenda before the next page load.
    internal BuilderTripSetupDto? MatchingSetup(Guid tripId, int revision) =>
        sessionService.HasSession && sessionService.HasKnownValidAccess && sessionService.CurrentTripId == tripId
        && _contextVersion == sessionService.ContextVersion && _current is { IsConfigured: true } setup
        && setup.TripId == tripId && setup.Revision == revision ? ForCurrentAccess(setup) : null;

    // Appearance must not trigger a network refresh or overwrite the editor's copy.
    internal async Task<BuilderTripSetupDto?> GetLocalSetupAsync()
    {
        var version = sessionService.ContextVersion;
        if (!sessionService.HasSession || !sessionService.HasKnownValidAccess
            || sessionService.CurrentTripId is not { } tripId) return null;
        var setup = _contextVersion == version ? _current
            : (await offlineCacheService.GetAsync<BuilderTripSetupDto>(GetCacheKey()).ConfigureAwait(false))?.Value;
        if (sessionService.ContextVersion != version || !sessionService.HasKnownValidAccess
            || setup is not { IsConfigured: true } || setup.TripId != tripId) return null;
        return ForCurrentAccess(setup);
    }

    public async Task<BuilderTripSetupDto?> GetAsync(
        string token,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        if (!sessionService.HasKnownValidAccess) return null;
        var contextVersion = sessionService.ContextVersion;
        if (!forceRefresh && _current is not null && _contextVersion == contextVersion) return _current;

        await _loadLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (contextVersion != sessionService.ContextVersion) return null;
            if (!forceRefresh && _current is not null && _contextVersion == contextVersion) return _current;
            var key = GetCacheKey();
            // On a cold edit, keep a local fallback for transport failures, but
            // still verify the revision before displaying the editable setup.
            if (!forceRefresh || _contextVersion != contextVersion)
            {
                var cached = await offlineCacheService.GetAsync<BuilderTripSetupDto>(key, cancellationToken).ConfigureAwait(false);
                if (contextVersion != sessionService.ContextVersion) return null;
                if (cached is not null && _contextVersion != contextVersion)
                {
                    _current = ForCurrentAccess(cached.Value);
                    _contextVersion = contextVersion;
                    SetupChanged?.Invoke(this, EventArgs.Empty);
                }
                if (!forceRefresh && _contextVersion == contextVersion) return _current;
            }

            var setup = await apiClient.GetBuilderTripSetupAsync(token, cancellationToken).ConfigureAwait(false);
            if (setup is null || contextVersion != sessionService.ContextVersion) return null;
            await SaveAsync(setup, cancellationToken).ConfigureAwait(false);
            return _contextVersion == contextVersion && contextVersion == sessionService.ContextVersion ? _current : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException)
        {
            logger.LogInformation("Builder setup cache kept after transient failure ({ErrorType}).", exception.GetType().Name);
            return _contextVersion == contextVersion && contextVersion == sessionService.ContextVersion ? _current : null;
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
            SetupChanged?.Invoke(this, EventArgs.Empty);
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
        SetupChanged?.Invoke(this, EventArgs.Empty);
    }

    private string GetCacheKey() =>
        $"builder-trip-v1-{System.Globalization.CultureInfo.CurrentUICulture.Name}-trip-{sessionService.CurrentTripId?.ToString() ?? "auto"}-{sessionService.CurrentUserId?.ToString() ?? "anonymous"}";
}
