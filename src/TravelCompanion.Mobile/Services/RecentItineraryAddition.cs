using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

// One undo target per active session. Never infer it from a place or the last row in the agenda.
internal sealed class RecentItineraryAddition
{
    private static RecentItineraryAddition? _latest;
    private readonly string _scope;
    private readonly long _version;
    private int _busy;
    private bool _checkFirst;

    public Guid TripId { get; }
    public Guid ItemId { get; }
    public int Revision { get; }

    private RecentItineraryAddition(AuthSessionService sessions, Guid trip, Guid item, int revision)
    {
        _scope = sessions.SyncScope;
        _version = sessions.ContextVersion;
        TripId = trip;
        ItemId = item;
        Revision = revision;
    }

    private static bool IsAddedVisit(ScheduleItemDto item) => item.IsTravelerOwned && (item.IsRecommendation
        || item.CanEditPersonalEvent && (item.RecommendationId.HasValue || !string.IsNullOrWhiteSpace(item.ProviderPlaceId)));

    public static void Remember(AuthSessionService sessions, ScheduleItemDto? item, int revision)
    {
        if (sessions.CurrentTripId is not { } trip || !sessions.CanEditItinerary || sessions.MustChangePassword
            || item is null || item.Id == Guid.Empty || !IsAddedVisit(item)) return;
        Interlocked.Exchange(ref _latest, new(sessions, trip, item.Id, revision));
    }

    private bool Current(AuthSessionService sessions) => ReferenceEquals(Volatile.Read(ref _latest), this)
        && sessions.ContextVersion == _version && sessions.CurrentTripId == TripId
        && sessions.HasSession && !sessions.MustChangePassword && sessions.CanEditItinerary && _scope == sessions.SyncScope;

    public static RecentItineraryAddition? Find(AuthSessionService sessions, TripScheduleDto? schedule)
    {
        var last = Volatile.Read(ref _latest);
        return last != null && schedule != null && last.Current(sessions) && schedule.TripId == last.TripId
            && schedule.Revision == last.Revision && schedule.Items.Any(i => i.Id == last.ItemId && IsAddedVisit(i))
            ? last : null;
    }

    internal enum Outcome { Removed, Changed, Unconfirmed, Cancelled }
    internal sealed record Result(Outcome Status, int Revision = 0, TripScheduleDto? Schedule = null);

    // If the server may already have deleted the visit, read the authoritative day first.
    public async Task<Result> UndoAsync(AuthSessionService sessions, Func<bool> stillVisible,
        Func<Task<ItineraryItemMutationResponse?>> remove, Func<Task<TripScheduleDto?>> reload, CancellationToken ct)
    {
        bool Active() => !ct.IsCancellationRequested && Current(sessions) && stillVisible();
        if (!Active() || Interlocked.Exchange(ref _busy, 1) != 0) return new(Outcome.Cancelled);
        try
        {
            if (_checkFirst && await ReconcileAsync() is { } known) return known;
            if (!Active()) return new(Outcome.Cancelled);
            _checkFirst = true;
            ItineraryItemMutationResponse? result;
            try { result = await remove(); }
            catch (Exception ex) when (IsTransportError(ex)) { result = null; }
            if (!Active()) return new(Outcome.Cancelled);
            if (result is { Success: true } && result.DeletedItemId == ItemId && result.Revision > Revision)
                return Finish(new(Outcome.Removed, result.Revision));
            return await ReconcileAsync() ?? new(Outcome.Unconfirmed);
        }
        finally { Volatile.Write(ref _busy, 0); }

        async Task<Result?> ReconcileAsync()
        {
            TripScheduleDto? latest;
            try { latest = await reload(); }
            catch (Exception ex) when (IsTransportError(ex)) { latest = null; }
            if (!Active()) return new(Outcome.Cancelled);
            if (latest == null || latest.TripId != TripId || latest.Revision < Revision) return new(Outcome.Unconfirmed);
            var visit = latest.Items.FirstOrDefault(i => i.Id == ItemId);
            if (visit == null)
                return latest.Revision > Revision ? Finish(new(Outcome.Removed, latest.Revision, latest)) : new(Outcome.Unconfirmed);
            if (latest.Revision != Revision || !IsAddedVisit(visit))
                return Finish(new(Outcome.Changed, latest.Revision, latest));
            return null;
        }

        Result Finish(Result outcome)
        {
            Interlocked.CompareExchange(ref _latest, null, this);
            return outcome;
        }
    }

    private static bool IsTransportError(Exception ex) =>
        ex is HttpRequestException or OperationCanceledException or IOException or System.Text.Json.JsonException;
}
