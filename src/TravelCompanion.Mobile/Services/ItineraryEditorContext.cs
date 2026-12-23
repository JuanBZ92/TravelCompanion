using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

internal sealed class ItineraryEditorContext
{
    private long? _sessionVersion;
    public int Revision { get; set; }
    public bool IsCurrent(long sessionVersion) => _sessionVersion == sessionVersion;

    internal async Task<ItineraryItemMutationResponse?> SubmitAsync(
        ItineraryItemMutationRequest request, bool creating, AuthSessionService session, DayPlannerStore drafts,
        Func<ItineraryItemMutationRequest, Task<ItineraryItemMutationResponse?>> send,
        Func<Task<bool>> confirmOverlap, CancellationToken ct)
    {
        var version = session.ContextVersion;
        var denials = session.AccessDenials;
        bool Current() => session.HasSession && session.HasKnownValidAccess && !session.MustChangePassword
            && session.ContextVersion == version && IsCurrent(version) && session.AccessDenials == denials
            && (!request.ExpectedTripId.HasValue || request.ExpectedTripId == session.CurrentTripId);
        if (!Current()) return null;
        try
        {
            if (creating) request = await drafts.PrepareCreationAsync(request, version, ct);
            ct.ThrowIfCancellationRequested();
            if (!Current()) return null;
            var result = await send(request);
            if (!Current() || ct.IsCancellationRequested) return null;
            var declined = false;
            if (result?.HasOverlap == true)
            {
                ct.ThrowIfCancellationRequested();
                declined = !await confirmOverlap();
                ct.ThrowIfCancellationRequested();
                if (!Current()) return null;
                if (!declined) result = await send(request with { ConfirmOverlap = true });
            }

            if (creating && Current() && !ct.IsCancellationRequested && (result?.Success == true || declined))
            {
                // If cleanup fails, the same key can still safely recover the acknowledged item.
                try { await drafts.FinishCreationAsync(request.IdempotencyKey, version); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            return result;
        }
        catch (OperationCanceledException) when (!Current()) { return null; }
    }

    public async Task<BuilderTripSetupDto?> LoadAsync(long sessionVersion, Guid? tripId,
        Func<Task<BuilderTripSetupDto?>> loadFromServer, Func<long> currentSessionVersion)
    {
        _sessionVersion = null;
        var setup = await loadFromServer();
        if (setup is null || !setup.IsConfigured || !tripId.HasValue || setup.TripId != tripId || currentSessionVersion() != sessionVersion)
            return null;
        Revision = setup.Revision;
        _sessionVersion = sessionVersion;
        return setup;
    }
}
