using System.Collections.Concurrent;
using System.Text.Json;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed class AuthSessionService
{
    internal event EventHandler? SyncRequested;
    public void RequestSync() => SyncRequested?.Invoke(this, EventArgs.Empty);
    public string SyncScope => $"{CurrentUserId}-{CurrentTripId}-{Token}";
    public MobileFeatureFlagsDto Features { get; private set; } = new();
    public bool HasFeatureSettings { get; private set; }
    public Guid? CurrentUserId { get; set; } = Guid.NewGuid();
    public bool HasSession => CurrentUserId.HasValue;
    public Guid? CurrentTripId { get; set; } = Guid.NewGuid();
    public long ContextVersion { get; set; } = 1;
    internal long AccessDenials { get; private set; }
    public bool HasKnownValidAccess { get; set; } = true;
    public bool HasActiveAccess => HasSession && HasKnownValidAccess && !TrialRevoked;
    public bool TrialRevoked { get; set; }
    public SessionAccessMode AccessMode { get; set; } = SessionAccessMode.Builder;
    public bool IsFreeMapPreview => AccessMode == SessionAccessMode.FreeMapPreview;
    public string CatalogCachePrefix => AccessMode is SessionAccessMode.FreeMapPreview or SessionAccessMode.BuilderReadOnly
        ? "free-selection-" : string.Empty;
    public string Token { get; set; } = "synthetic-a";
    public Task<string?> GetTokenAsync() => Task.FromResult<string?>(Token);
    internal void ExpireIfCurrent(long expectedVersion)
    {
        if (ContextVersion != expectedVersion) return;
        AccessDenials++;
        HasKnownValidAccess = false;
        HasFeatureSettings = false;
        Features = new();
    }
    internal void HideFeaturesIfCurrent(long expectedVersion)
    {
        if (ContextVersion != expectedVersion) return;
        AccessDenials++;
        HasFeatureSettings = false;
        Features = new();
    }
    internal long? TryApplySyncState(MobileSyncStateDto state, long expectedVersion, long expectedDenials)
    {
        if (ContextVersion != expectedVersion || AccessDenials != expectedDenials || !HasSession
            || state.TripId.HasValue && state.TripId != CurrentTripId) return null;
        AccessMode = state.AccessMode ?? AccessMode;
        HasKnownValidAccess = state.AccessExpiresAtUtc > DateTimeOffset.UtcNow;
        HasFeatureSettings = HasKnownValidAccess && state.TripId == CurrentTripId && state.Features is { Revision: >= 0 };
        Features = HasFeatureSettings ? state.Features! : new();
        if (state.TrialAccess?.IsTrial == true) ContextVersion++;
        return ContextVersion;
    }
}

public sealed record MobileSyncCheckResult(ApiCallStatus Status, MobileSyncStateDto? State, string? ETag, bool NotModified);

public sealed class TravelCompanionApiClient
{
    public required MobileSyncStateDto State { get; set; }
    public required MobileBootstrapDto Bootstrap { get; set; }
    public int ScheduleRequests { get; private set; }
    public int BootstrapRequests { get; private set; }
    public bool ScheduleUnavailable { get; set; }
    public Func<Task>? BeforeScheduleResponse { get; set; }
    public Func<Task>? BeforeBootstrapResponse { get; set; }
    public Func<Task>? BeforeSyncResponse { get; set; }
    public ApiCallStatus SyncStatus { get; set; } = ApiCallStatus.Success;
    public ApiCallStatus BootstrapStatus { get; set; } = ApiCallStatus.Success;
    public string? LastSyncETag { get; private set; }
    public List<int> Responses { get; } = [];
    public List<SaveItineraryItemRequest> Saves { get; } = [];
    public Func<SaveItineraryItemRequest, CancellationToken, Task<SaveItineraryItemResponse?>>? SaveHandler { get; set; }

    public Task<SaveItineraryItemResponse?> SaveItineraryItemAsync(
        string token, SaveItineraryItemRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Saves.Add(request);
        return SaveHandler?.Invoke(request, cancellationToken)
            ?? throw new InvalidOperationException("Unexpected itinerary write");
    }

    public async Task<MobileSyncCheckResult> GetMobileSyncStateAsync(string token, string? etag, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        LastSyncETag = etag;
        var state = State;
        var current = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(state)));
        var unchanged = current == etag;
        Responses.Add(unchanged ? 304 : 200);
        if (BeforeSyncResponse is { } wait) await wait();
        if (SyncStatus != ApiCallStatus.Success) return new(SyncStatus, null, null, false);
        return new MobileSyncCheckResult(ApiCallStatus.Success, unchanged ? null : state, current, unchanged);
    }
    public async Task<TripScheduleDto?> GetScheduleAsync(string token, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ScheduleRequests++;
        var result = ScheduleUnavailable ? null : Bootstrap.Schedule;
        if (BeforeScheduleResponse is { } wait) await wait();
        return result;
    }
    public async Task<ApiCallResult<MobileBootstrapDto>> GetMobileBootstrapResultAsync(
        string token, string? destinationSlug = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        BootstrapRequests++;
        var response = BootstrapStatus == ApiCallStatus.Success
            ? ApiCallResult<MobileBootstrapDto>.Success(Bootstrap)
            : new ApiCallResult<MobileBootstrapDto>(BootstrapStatus);
        // A response already produced by the server can arrive after local cancellation.
        if (BeforeBootstrapResponse is { } wait) await wait();
        return response;
    }
    public Task<IReadOnlyList<TravelPackageDto>> GetPackagesAsync(string? slug, string? token, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TravelPackageDto>>([]);
}

public sealed record OfflineCacheMetadata(Guid? UserId, Guid? TripId, Guid? DestinationId, string? DestinationSlug,
    string Language, string DataScope, string DataVersion, int CacheFormatVersion = 2);
public sealed record OfflineCacheResult<T>(T Value, DateTimeOffset SavedAt, OfflineCacheMetadata? Metadata = null);

// Keeping only JSON between restarts prevents in-memory record identity from masking incomplete writes.
public sealed class OfflineCacheService
{
    public Dictionary<string, MobileBootstrapDto> OtherLanguage { get; } = [];
    public Task<OfflineCacheResult<T>?> GetOtherLanguageAsync<T>(string key, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(OtherLanguage.GetValueOrDefault(key) is T value
            ? new OfflineCacheResult<T>(value, DateTimeOffset.UtcNow) : null);
    }

    private readonly ConcurrentDictionary<string, byte[]> entries = new();
    private Func<int, Task>? BeforeSnapshotWrite { get; set; }
    private int _writes;
    public void OnWrite(Func<int, Task> hook)
    {
        _writes = 0;
        BeforeSnapshotWrite = hook;
    }

    public MobileBootstrapDto[] Snapshots => entries
        .Where(x => x.Key.StartsWith("mobile-bootstrap-", StringComparison.Ordinal)
            && !x.Key.StartsWith("mobile-bootstrap-pending-", StringComparison.Ordinal))
        .Select(x => JsonSerializer.Deserialize<OfflineCacheResult<MobileBootstrapDto>>(x.Value)!.Value)
        .ToArray();

    public Task<OfflineCacheResult<T>?> GetAsync<T>(string key, TimeSpan? maxAge = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(entries.TryGetValue(key, out var bytes)
            ? JsonSerializer.Deserialize<OfflineCacheResult<T>>(bytes) : null);
    }
    public Task<OfflineCacheResult<T>?> GetAsync<T>(string key, CancellationToken cancellationToken) =>
        GetAsync<T>(key, null, cancellationToken);
    public Task SaveAsync<T>(string key, T value, CancellationToken cancellationToken = default) =>
        SaveAsync(key, value, null, cancellationToken);

    public async Task SaveAsync<T>(string key, T value, OfflineCacheMetadata? metadata, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (value is MobileBootstrapDto && BeforeSnapshotWrite is { } hook)
            await hook(Interlocked.Increment(ref _writes));
        cancellationToken.ThrowIfCancellationRequested();
        entries[key] = JsonSerializer.SerializeToUtf8Bytes(new OfflineCacheResult<T>(value, DateTimeOffset.UtcNow, metadata));
    }

    public Task DeleteAsync(string key)
    {
        entries.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task DeleteByPrefixAndSuffixAsync(string prefix, string suffix)
    {
        foreach (var key in entries.Keys.Where(k => k.StartsWith(prefix) && k.EndsWith(suffix)))
            entries.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}

public static class MainThread
{
    public static AsyncLocal<Action<Action>?> Dispatch { get; } = new();
    public static void BeginInvokeOnMainThread(Action action)
    {
        if (Dispatch.Value is { } dispatch) dispatch(action);
        else action();
    }
}

public enum NetworkAccess { Internet, None }
public sealed class ConnectivityChangedEventArgs(NetworkAccess access) : EventArgs { public NetworkAccess NetworkAccess => access; }
public sealed class Connectivity
{
    private static readonly AsyncLocal<Connectivity?> Instance = new();
    public static Connectivity Current => Instance.Value ??= new();
    public NetworkAccess NetworkAccess { get; private set; } = NetworkAccess.Internet;
    public event EventHandler<ConnectivityChangedEventArgs>? ConnectivityChanged;
    public void Notify(NetworkAccess access)
    {
        NetworkAccess = access;
        ConnectivityChanged?.Invoke(this, new(access));
    }
}
public sealed class MobileDiscoverStore
{
    public int Invalidations { get; private set; }
    public void Invalidate() => Invalidations++;
    public Task<MobileDiscoverDto?> RefreshAsync(string token, string? slug, CancellationToken ct) => Task.FromResult<MobileDiscoverDto?>(null);
}
public sealed class MobileTodayStore { public Task InvalidateAllAsync() => Task.CompletedTask; }
public sealed class FreeMapStore
{
    public int Clears { get; private set; }
    public Task ClearAsync() { Clears++; return Task.CompletedTask; }
    public Task<OfflineCacheResult<IReadOnlyList<FreeMapCityDto>>?> GetCachedCitiesAsync(CancellationToken ct) =>
        Task.FromResult<OfflineCacheResult<IReadOnlyList<FreeMapCityDto>>?>(null);
}
public sealed class FavoritesService { public Task ReplayAsync(CancellationToken ct) => Task.CompletedTask; }
public sealed class JournalStore { public Task ReplayPendingAsync(CancellationToken ct) => Task.CompletedTask; }
public sealed class ExpenseStore { public Task ReplayPendingAsync(CancellationToken ct) => Task.CompletedTask; }
