using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

internal enum BuilderTripDeletionResult { Deleted, Cancelled, Unavailable, TripChanged, MissingToken }

internal sealed class BuilderTripDeletionFlow(AuthSessionService session, Guid tripId, Func<bool> canManage)
{
    public long ContextVersion { get; } = session.ContextVersion;
    public bool IsCurrent => session.ContextVersion == ContextVersion && session.HasSession && session.CurrentTripId == tripId;
    // Sync can revoke editing without changing the user, trip or session version.
    private bool CanDelete => IsCurrent && session.CanEditItinerary && canManage();

    public async Task<BuilderTripDeletionResult> ExecuteAsync(
        Func<string, CancellationToken, Task<BuilderTripSetupDto?>> loadFresh,
        Func<BuilderTripSetupDto, Task<bool>> confirm,
        Func<string, DeleteBuilderTripSetupRequest, CancellationToken, Task> delete,
        CancellationToken cancellationToken)
    {
        if (!CanDelete) return BuilderTripDeletionResult.Cancelled;
        var token = await session.GetTokenAsync();
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanDelete) return BuilderTripDeletionResult.Cancelled;
        if (string.IsNullOrWhiteSpace(token)) return BuilderTripDeletionResult.MissingToken;

        // A cached revision (including an offline fallback) cannot authorize deletion.
        var setup = await loadFresh(token, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanDelete) return BuilderTripDeletionResult.Cancelled;
        if (setup is null) return BuilderTripDeletionResult.Unavailable;
        if (setup.TripId != tripId) return BuilderTripDeletionResult.TripChanged;
        if (!await confirm(setup)) return BuilderTripDeletionResult.Cancelled;
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanDelete) return BuilderTripDeletionResult.Cancelled;

        // Keep the revision the user confirmed. A conflict must require another confirmation.
        await delete(token, new DeleteBuilderTripSetupRequest(tripId, setup.Revision), cancellationToken);
        return BuilderTripDeletionResult.Deleted;
    }

    public async Task<(bool Sent, ItineraryItemMutationResponse? Result)> DeleteItemAsync(
        Func<Task<bool>> confirm, Func<int?> currentRevision, Func<string, Task<BuilderTripSetupDto?>> load,
        Func<string, int, Task<ItineraryItemMutationResponse?>> delete)
    {
        if (!CanDelete) return default;
        if (!await confirm() || !CanDelete) return default;
        var token = await session.GetTokenAsync();
        if (!CanDelete || string.IsNullOrWhiteSpace(token)) return default;
        var revision = currentRevision();
        if (!revision.HasValue)
        {
            var setup = await load(token);
            if (setup?.TripId != tripId || !CanDelete) return default;
            revision = setup.Revision;
        }
        return (true, await delete(token, revision.Value));
    }
}
