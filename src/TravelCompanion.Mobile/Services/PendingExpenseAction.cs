namespace TravelCompanion.Mobile.Services;

/// <summary>One continuation across the pass screen. Never persist an export intent.</summary>
public sealed class PendingExpenseAction
{
    private sealed record Request(Guid User, Guid Trip, string Action, bool FromFree);
    private readonly AuthSessionService sessions;
    private Request? pending;

    public PendingExpenseAction(AuthSessionService sessions)
    {
        this.sessions = sessions;
        // Both services are app singletons. A disabled export must not reappear after re-enabling it.
        sessions.StateChanged += (_, _) =>
        {
            if (Volatile.Read(ref pending) is { } current && !Allowed(current) && !WaitingForPassSettings(current))
                Interlocked.CompareExchange(ref pending, null, current);
        };
    }

    public void Remember(JournalScope scope, string action)
    {
        var request = new Request(scope.UserId, scope.TripId, action, sessions.IsFreeMapPreview);
        Interlocked.Exchange(ref pending, scope.Version == sessions.ContextVersion && Allowed(request) ? request : null);
    }

    public async Task<string?> TakeAsync(JournalScope? scope, bool premium, Func<Task<bool>> refresh)
    {
        var request = Interlocked.Exchange(ref pending, null);
        if (request is null || !premium || scope is not { } current || current.Version != sessions.ContextVersion
            || current.UserId != request.User || current.TripId != request.Trip) return null;
        // A successful redemption replaces the session before its first sync. Never use Free's old flag.
        if (WaitingForPassSettings(request) && !await refresh()) return null;
        return current.Version == sessions.ContextVersion && Allowed(request) ? request.Action : null;
    }

    private bool WaitingForPassSettings(Request request) =>
        request is { FromFree: true, Action: "export" } && sessions.HasSession && sessions.HasKnownValidAccess
        && sessions.AccessMode == TravelCompanion.Shared.SessionAccessMode.Builder
        && sessions.CurrentUserId == request.User && sessions.CurrentTripId == request.Trip
        && !sessions.HasFeatureSettings;

    private bool Allowed(Request request) => sessions.HasSession && sessions.HasKnownValidAccess
        && sessions.CurrentUserId == request.User && sessions.CurrentTripId == request.Trip
        && (request.Action == "breakdown" || request.Action == "export" && TripExtras.For(sessions).ExpensesCsv);
}
