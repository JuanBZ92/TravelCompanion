using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

// Both keys are captured before awaiting I/O. Only the two durable snapshots acknowledge a revision.
internal readonly record struct MobileBootstrapCopies(string Automatic, string Destination)
{
    internal async Task<bool> NeedsItineraryAsync(OfflineCacheService cache, MobileSyncStateDto state, CancellationToken ct)
    {
        if (state.TripId is null) return false;
        var automatic = (await cache.GetAsync<MobileBootstrapDto>(Automatic, ct).ConfigureAwait(false))?.Value;
        var scoped = Automatic == Destination ? automatic
            : (await cache.GetAsync<MobileBootstrapDto>(Destination, ct).ConfigureAwait(false))?.Value;
        ct.ThrowIfCancellationRequested();

        // On first use the screen owns the initial bootstrap.
        if (automatic is null && scoped is null) return false;
        int? Revision(MobileBootstrapDto? copy) =>
            copy?.Destination?.Id == state.DestinationId && copy?.Schedule is { } schedule
            && schedule.TripId == state.TripId ? schedule.Revision : null;
        // A local edit or the schedule endpoint may be ahead of the last observed sync-state.
        return Revision(automatic) is not { } revision || revision < state.ItineraryVersion || Revision(scoped) != revision;
    }

    internal async Task<bool> SaveAsync(OfflineCacheService cache, MobileBootstrapDto snapshot,
        OfflineCacheMetadata metadata, Func<bool> isCurrent, CancellationToken ct)
    {
        if (!isCurrent()) return false;
        await cache.SaveAsync(Automatic, snapshot, metadata, ct).ConfigureAwait(false);
        if (!isCurrent()) return false;
        if (Automatic != Destination)
            await cache.SaveAsync(Destination, snapshot, metadata, ct).ConfigureAwait(false);
        return isCurrent();
    }
}
