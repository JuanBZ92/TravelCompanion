using System.Security.Cryptography;
using System.Text.Json;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed record DayPlannerDraft(DayPlanOptionsDto? Options, DayPlanRequest? Request,
    DayPlanResponse? Proposal, IReadOnlyList<Guid> SelectedStopIds, DayPlanApplyRequest? PendingApplication = null,
    IReadOnlyList<Guid>? SavedStopIds = null, int? AppliedRevision = null,
    DateOnly? SelectedDate = null, int DayCount = 1, DayPlanPreferencesDto? Preferences = null,
    DayPlanReplaceRequest? PendingReplacement = null, IReadOnlyList<Guid>? SeenRecommendationIds = null,
    DayPlanRequest? ProposalRequest = null, DayPlannerAlternative? PreviousAlternative = null);

public sealed record DayPlannerAlternative(DayPlanResponse Proposal, DayPlanRequest? Request,
    IReadOnlyList<Guid> SelectedStopIds, IReadOnlyList<Guid> SavedStopIds, int AppliedRevision,
    IReadOnlyList<Guid> SeenRecommendationIds);

// Scope keys and the existing encrypted atomic writer keep previews private/offline.
public sealed class DayPlannerStore(OfflineCacheService cache, AuthSessionService sessions)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly HashSet<Guid> deletedUsers = [];
    private readonly HashSet<(Guid, Guid)> deletedTrips = [];
    private static string Key(Guid user, Guid trip) => $"personal-planner-{user}-{trip}";
    private void Check(Guid user, Guid trip, long contextVersion)
    {
        if (!sessions.HasSession || sessions.ContextVersion != contextVersion || sessions.CurrentUserId != user || sessions.CurrentTripId != trip
            || deletedUsers.Contains(user) || deletedTrips.Contains((user, trip))) throw new OperationCanceledException();
    }
    public async Task<DayPlannerDraft?> ReadAsync(Guid user, Guid trip, CancellationToken ct = default)
    {
        var contextVersion = sessions.ContextVersion;
        await gate.WaitAsync(ct);
        try
        {
            Check(user, trip, contextVersion);
            var value = (await cache.GetAsync<DayPlannerDraft>(Key(user, trip), cancellationToken: ct))?.Value;
            Check(user, trip, contextVersion);
            return value;
        }
        finally { gate.Release(); }
    }
    public async Task SaveAsync(Guid user, Guid trip, DayPlannerDraft draft, CancellationToken ct = default)
    {
        var contextVersion = sessions.ContextVersion;
        await gate.WaitAsync(ct);
        try { Check(user, trip, contextVersion); await cache.SaveAsync(Key(user, trip), draft, ct); Check(user, trip, contextVersion); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        { throw new DayPlannerStorageException(error); }
        finally { gate.Release(); }
    }

    // The editor never replays automatically. Keep only the content fingerprint and
    // the random server key, encrypted alongside the trip's other pending plans.
    internal async Task<ItineraryItemMutationRequest> PrepareCreationAsync(
        ItineraryItemMutationRequest request, long version, CancellationToken ct)
    {
        var (user, trip) = CreationScope();
        var path = Key(user, trip) + "-creations";
        var content = request with { ExpectedRevision = 0, IdempotencyKey = "", ConfirmOverlap = false };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(content);
        string fingerprint;
        try { fingerprint = Convert.ToHexString(SHA256.HashData(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
        await gate.WaitAsync(ct);
        try
        {
            Check(user, trip, version);
            var pending = (await cache.GetAsync<Dictionary<string, string>>(path, ct))?.Value;
            Check(user, trip, version);
            if (pending is not null && pending.TryGetValue(fingerprint, out var saved))
                return request with { IdempotencyKey = saved };
            var newKey = Guid.NewGuid().ToString("N");
            var updated = new Dictionary<string, string>(pending ?? []) { [fingerprint] = newKey };
            await cache.SaveAsync(path, updated, ct);
            Check(user, trip, version);
            return request with { IdempotencyKey = newKey };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        { throw new DayPlannerStorageException(error); }
        finally { gate.Release(); }
    }

    internal async Task FinishCreationAsync(string idempotencyKey, long version)
    {
        var (user, trip) = CreationScope();
        var path = Key(user, trip) + "-creations";
        await gate.WaitAsync();
        try
        {
            Check(user, trip, version);
            var pending = (await cache.GetAsync<Dictionary<string, string>>(path))?.Value;
            Check(user, trip, version);
            if (pending is null || !pending.ContainsValue(idempotencyKey)) return;
            var remaining = pending.Where(item => item.Value != idempotencyKey).ToDictionary();
            if (remaining.Count == 0) await cache.DeleteAsync(path);
            else await cache.SaveAsync(path, remaining);
        }
        finally { gate.Release(); }
    }

    private (Guid User, Guid Trip) CreationScope() =>
        sessions.CurrentUserId is { } user && sessions.CurrentTripId is { } trip
            ? (user, trip) : throw new OperationCanceledException();

    public async Task DeleteAccountAsync(Guid user)
    {
        await gate.WaitAsync();
        try { deletedUsers.Add(user); await cache.DeleteByPrefixAsync($"personal-planner-{user}-"); }
        finally { gate.Release(); }
    }
    public async Task DeleteTripAsync(Guid user, Guid trip)
    {
        await gate.WaitAsync();
        try { deletedTrips.Add((user, trip)); await cache.DeleteByPrefixAsync(Key(user, trip)); }
        finally { gate.Release(); }
    }
    // A proposal is authorized for its original account. Linking drops its preview;
    // confirmed itinerary items transfer through the backend's existing account link.
    public async Task DiscardLinkedPreviewAsync(AuthSessionDto verified)
    {
        var version = sessions.ContextVersion;
        var trip = sessions.CurrentTripId;
        if (verified.LinkedFromUserId is not { } source || verified.UserId == source
            || !sessions.HasSession || sessions.CurrentUserId != source) return;
        await gate.WaitAsync();
        try
        {
            if (!sessions.HasSession || sessions.CurrentUserId != source || sessions.CurrentTripId != trip
                || sessions.ContextVersion != version) return;
            deletedUsers.Add(source);
            await cache.DeleteByPrefixAsync($"personal-planner-{source}-");
        }
        finally { gate.Release(); }
    }
}

internal sealed class DayPlannerStorageException(Exception innerException)
    : Exception("The planner could not be saved on this device.", innerException);
