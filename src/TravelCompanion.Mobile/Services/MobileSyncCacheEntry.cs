using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed record MobileSyncCacheEntry(MobileSyncStateDto State, string? ETag, DateTimeOffset CheckedAtUtc,
    bool CatalogRefreshPending = false)
{
    // Receiving an ETag does not mean the corresponding places are on disk yet.
    public static MobileSyncCacheEntry Observe(MobileSyncCacheEntry? cached, MobileSyncStateDto state, string? etag)
    {
        if (!state.CatalogAvailable && cached is not null)
        {
            // Access and itinerary data are still authoritative during a catalog outage.
            state = state with
            {
                CatalogVersion = cached.State.CatalogVersion,
                FreeCatalogVersion = cached.State.FreeCatalogVersion
            };
        }
        return new(state, etag, DateTimeOffset.UtcNow, cached is not null &&
            (cached.CatalogRefreshPending || cached.State.CatalogVersion != state.CatalogVersion));
    }

    public MobileSyncComparison Compare(MobileSyncStateDto? previous) => new(
        previous, State, State.CatalogAvailable && CatalogRefreshPending,
        previous is not null && previous.ItineraryVersion != State.ItineraryVersion,
        previous is not null && previous.DocumentsVersion != State.DocumentsVersion,
        previous is not null && previous.TodayPersonalizationVersion != State.TodayPersonalizationVersion,
        State.CatalogAvailable && previous is not null && previous.FreeCatalogVersion != State.FreeCatalogVersion,
        previous is null);
}

public sealed record MobileSyncComparison(
    MobileSyncStateDto? Previous,
    MobileSyncStateDto Current,
    bool CatalogChanged,
    bool ItineraryChanged,
    bool DocumentsChanged,
    bool TodayChanged,
    bool FreeCatalogChanged,
    bool RequiresScopeRecovery);
