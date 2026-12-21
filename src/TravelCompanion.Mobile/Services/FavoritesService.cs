using System.Text.Json;

namespace TravelCompanion.Mobile.Services;

// Persist only IDs and the last intended state for each pending change. Never mix accounts.
public sealed class FavoritesService(AuthSessionService session, TravelCompanionApiClient api)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private sealed record State(HashSet<Guid> Ids, Dictionary<Guid, bool> Pending);
    private static string Key(Guid userId) => $"favorite-places-{userId:N}";

    private static State Read(Guid userId)
    {
        var json = Preferences.Default.Get(Key(userId), "");
        if (json.Length > 0)
        {
            try
            {
                if (JsonSerializer.Deserialize<State>(json) is { Ids: not null, Pending: not null } state)
                    return state;
            }
            catch (JsonException) { }
        }
        return new([], []);
    }

    private static void Save(Guid userId, State state) =>
        Preferences.Default.Set(Key(userId), JsonSerializer.Serialize(state));

    // The catalog has no aggregate favorite flag. Read one local snapshot for the
    // whole view, including unconfirmed toggles, without loading every place.
    public IReadOnlySet<Guid> KnownIds()
    {
        var context = session.ContextVersion;
        if (!session.HasSession || !session.HasKnownValidAccess || session.CurrentUserId is not Guid userId)
            return new HashSet<Guid>();
        var ids = Read(userId).Ids;
        return context == session.ContextVersion && session.CurrentUserId == userId && session.HasKnownValidAccess
            ? ids : new HashSet<Guid>();
    }

    public bool IsFavorite(Guid id) => KnownIds().Contains(id);

    public async Task ObserveAsync(Guid userId, Guid id, bool saved, long context, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (ct.IsCancellationRequested || context != session.ContextVersion || session.CurrentUserId != userId
                || !session.HasSession || !session.HasKnownValidAccess || id == Guid.Empty) return;
            var state = Read(userId);
            if (state.Pending.ContainsKey(id)) return;
            if (saved) state.Ids.Add(id); else state.Ids.Remove(id);
            Save(userId, state);
        }
        finally { gate.Release(); }
    }

    public async Task ToggleAsync(Guid id)
    {
        var context = session.ContextVersion;
        if (id == Guid.Empty || !session.HasSession || !session.HasKnownValidAccess || session.CurrentUserId is not Guid userId) return;
        await gate.WaitAsync();
        try
        {
            if (context != session.ContextVersion || session.CurrentUserId != userId
                || !session.HasSession || !session.HasKnownValidAccess) return;
            var state = Read(userId);
            var adding = !state.Ids.Remove(id);
            if (adding) state.Ids.Add(id);
            state.Pending[id] = adding;
            Save(userId, state);
        }
        finally { gate.Release(); }
        await ReplayAsync();
    }

    public async Task ReplayAsync(CancellationToken ct = default)
    {
        var context = session.ContextVersion;
        if (!session.HasSession || !session.HasKnownValidAccess || session.CurrentUserId is not Guid userId) return;
        bool Current() => session.ContextVersion == context && session.CurrentUserId == userId && session.HasKnownValidAccess;
        await gate.WaitAsync(ct);
        try
        {
            var state = Read(userId);
            if (state.Pending.Count == 0) return;
            var token = await session.GetTokenAsync();
            if (string.IsNullOrEmpty(token)) return;
            foreach (var (id, adding) in state.Pending.ToArray())
            {
                if (!Current()) return;
                var result = await api.SetFavoriteAsync(token, id, adding, ct);
                if (!Current()) return;
                if (result == ApiCallStatus.Unauthorized)
                {
                    session.ExpireIfCurrent(context);
                    return;
                }
                if (result is ApiCallStatus.NotFound or ApiCallStatus.Forbidden)
                    state.Ids.Remove(id);
                else if (result != ApiCallStatus.Success) return;
                state.Pending.Remove(id);
                Save(userId, state);
            }
        }
        finally { gate.Release(); }
    }
}
