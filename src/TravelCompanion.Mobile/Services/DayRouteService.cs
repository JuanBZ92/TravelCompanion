using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

// One in-memory request for the visible leg. The map and its sheet share the
// same geometry; neither the geometry nor provider times enter offline storage.
internal sealed class DayRouteService(AuthSessionService session, TravelCompanionApiClient api,
    MobileBootstrapStore bootstrap, bool compatibleMap)
{
    private sealed record Key(long Version, Guid Trip, int Revision, DateOnly Date, ScheduleItemDto? From,
        ScheduleItemDto? To, string Mode, bool Online, bool RoutesAllowed, string? City);

    private Key? _key;
    private CancellationTokenSource? _pending;
    private long _generation;
    public Task<IReadOnlyList<ItineraryRoutePointDto>?> Geometry { get; private set; } =
        Task.FromResult<IReadOnlyList<ItineraryRoutePointDto>?>(null);

    public bool Select(TripScheduleDto schedule, DateOnly date, DayLeg leg, string mode, bool online, bool retry = false,
        string? city = null)
    {
        if (schedule.TripId != session.CurrentTripId || !DayMapMarker.CanRead(session)
            || date < schedule.StartsOn || date > schedule.EndsOn || mode is not ("WALK" or "TRANSIT" or "DRIVE"))
            return Clear();
        var key = new Key(session.ContextVersion, schedule.TripId, schedule.Revision, date, leg.Origin?.Item,
            leg.Destination?.Item, mode, online, compatibleMap && session.CanCalculateRoutes,
            leg.Origin is { HasCoordinates: true } ? null : city?.Trim());
        if (_key == key && !(retry && Geometry.IsCompletedSuccessfully && Geometry.Result is null
            && key.Online && key.RoutesAllowed && leg.CanDraw)) return false;

        Clear();
        _key = key;
        _pending = new();
        if (key.Online && key.RoutesAllowed && leg.CanDraw)
            Geometry = RequestAsync(key, _pending.Token);
        return true;
    }

    public bool Clear()
    {
        if (_key is null) return false;
        _generation++;
        _key = null;
        Geometry = Task.FromResult<IReadOnlyList<ItineraryRoutePointDto>?>(null);
        _pending?.Cancel();
        _pending?.Dispose();
        _pending = null;
        return true;
    }

    private bool Current(Key key) => ReferenceEquals(_key, key) && key.Version == session.ContextVersion
        && session.CurrentTripId == key.Trip && DayMapMarker.CanRead(session)
        && (!key.RoutesAllowed || session.CanCalculateRoutes);

    public bool IsCurrent(DayNearbyResult result)
    {
        if (_key is not { } key || !Current(key) || result.Generation != _generation) return false;
        var grants = CatalogAccess.Active(session, bootstrap.CurrentEntitlements, DateTimeOffset.UtcNow);
        return result.Places.All(p => CatalogAccess.Allows(grants, p.Place));
    }

    private async Task<IReadOnlyList<ItineraryRoutePointDto>?> RequestAsync(Key key, CancellationToken ct)
    {
        try
        {
            // Let the card settle before spending a provider request on a swipe.
            await Task.Delay(180, ct);
            var token = await session.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token) || !Current(key)) return null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            var request = new ItineraryRouteRequest(key.Mode)
            {
                OriginKind = "PreviousActivity", PreviousActivityId = key.From!.Id, IncludeGeometry = true,
                ExpectedTripId = key.Trip, ExpectedRevision = key.Revision
            };
            var response = await api.GetDayRouteAsync(token, key.To!.Id, request, timeout.Token);
            if (timeout.IsCancellationRequested || !Current(key)) return null;
            if (response.IsUnauthorized) session.ExpireIfCurrent(key.Version);
            if (response.Status == ApiCallStatus.Forbidden) session.DenyRoutesIfCurrent(key.Version);
            if (response.Value is not { Status: "Available", OriginKind: "PreviousActivity",
                    Geometry: { Count: >= 2 } path } value || value.Mode != key.Mode
                || path.Any(p => p is null || p.Latitude is not (>= -90 and <= 90)
                    || p.Longitude is not (>= -180 and <= 180))
                || path.All(p => p == path[0])) return null;
            return path;
        }
        catch (OperationCanceledException) { return null; }
        catch (Exception)
        {
            // Do not log addresses, provider data or authenticated response bodies.
            ClientDiagnostics.Record("day_route_unavailable");
            return null;
        }
    }

    public async Task<DayNearbyResult?> LoadNearbyAsync(TripScheduleDto schedule, DayLeg leg, DayGap? gap,
        bool retry, CancellationToken ct)
    {
        if (_key is not { } key || !Current(key) || key.From != leg.Origin?.Item || key.To != leg.Destination?.Item
            || schedule.TripId != key.Trip || schedule.Revision != key.Revision
            || gap is not null && (gap.Start >= gap.End || DateOnly.FromDateTime(gap.Start) != key.Date)) return null;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct, _pending!.Token);
        var token = lifetime.Token;
        try
        {
            var path = await Geometry.WaitAsync(token);
            if (!Current(key)) return null;
            var catalog = await ReadCatalogAsync(key, retry, token);
            if (!Current(key) || token.IsCancellationRequested) return null;
            var grants = CatalogAccess.Active(session, bootstrap.CurrentEntitlements, DateTimeOffset.UtcNow);
            var allJapan = gap is not null && session.CanEditItinerary && !session.IsFreeMapPreview;
            var places = await Task.Run(() => DayNearby.Rank(catalog, grants, schedule, leg.Origin, path, gap, token, key.City, allJapan), token);
            if (!Current(key) || token.IsCancellationRequested) return null;
            var result = new DayNearbyResult(path is not null, leg.Origin, leg.Destination, key.Date,
                key.Mode, places, gap, !key.Online, _generation, key.City);
            return IsCurrent(result) ? result : null;
        }
        catch (OperationCanceledException) { return null; }
    }

    private async Task<IReadOnlyList<RecommendationDto>> ReadCatalogAsync(Key key, bool retry, CancellationToken ct)
    {
        MobileBootstrapDto? data = null;
        try
        {
            // Bootstrap is scoped to the current user, trip and language. Its
            // Free selection contains only places unlocked by the server.
            data = (await bootstrap.GetCachedAsync(cancellationToken: ct))?.Value;
            if (key.Online && Current(key) && (data is null || retry && data.Recommendations.Count == 0)
                && await session.GetTokenAsync() is { Length: > 0 } token && Current(key))
            {
                var response = await bootstrap.RefreshResultAsync(token, cancellationToken: ct);
                if (response.IsUnauthorized && Current(key)) session.ExpireIfCurrent(key.Version);
                data = response.Value;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { ClientDiagnostics.Record("day_nearby_catalog_unavailable"); }
        return data is null || data.Entitlements.UserId != session.CurrentUserId
            || data.Schedule is { } stored && stored.TripId != key.Trip ? [] : data.Recommendations;
    }
}
