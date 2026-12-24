using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

internal sealed record DayNearbyPlace(RecommendationDto Place, double? DistanceMeters)
{
    public ExploreFilter Category => ExploreCatalog.Category(Place);
}

internal sealed record DayNearbyResult(bool AlongRoute, DayStop? Origin, DayStop? Destination, DateOnly Date,
    string Mode, IReadOnlyList<DayNearbyPlace> Places, DayGap? Gap, bool Offline, long Generation,
    string? City = null)
{
    public IReadOnlyList<DayNearbyPlace> ForFilter(ExploreFilter filter) =>
        filter == ExploreFilter.All ? Places : Places.Where(p => p.Category == filter).ToArray();

    public IReadOnlyList<DayNearbyPlace> Search(ExploreFilter filter, string query)
    {
        var eligible = ForFilter(filter);
        if (string.IsNullOrWhiteSpace(query)) return eligible;
        var score = CatalogSearch.CreateFieldScorer(query.Trim());
        return eligible.Where(entry =>
        {
            var p = entry.Place;
            return score(p.Title, $"{p.Neighborhood} {p.Category} {p.RefinedType} {string.Join(' ', p.Tags)}",
                p.DisplayDescription) > 0;
        }).ToArray();
    }
}

internal readonly record struct DayLeg(DayStop? Origin, DayStop? Destination)
{
    public bool CanDraw => Origin is { HasCoordinates: true } && Destination is { HasCoordinates: true }
        && Origin.Item.Id != Destination.Item.Id
        && (Origin.Item.Latitude != Destination.Item.Latitude || Origin.Item.Longitude != Destination.Item.Longitude);

    public IReadOnlyList<DayMapMarker> Bounds(IReadOnlyList<ItineraryRoutePointDto> route)
    {
        var latitudes = route.Select(p => (decimal)p.Latitude).Append(Origin!.Item.Latitude!.Value)
            .Append(Destination!.Item.Latitude!.Value);
        var longitudes = route.Select(p => (decimal)p.Longitude).Append(Origin.Item.Longitude!.Value)
            .Append(Destination.Item.Longitude!.Value);
        return [new(latitudes.Min(), longitudes.Min(), []), new(latitudes.Max(), longitudes.Max(), [])];
    }

    public static DayLeg Select(IReadOnlyList<DayStop> stops, Guid? active, DayGap? gap, string zoneId)
    {
        if (stops.Count == 0) return default;
        var index = DayMapMarker.Position(stops, active);
        if (gap is not null)
        {
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone)) return default;
            index = -1;
            for (var i = 0; i < stops.Count; i++)
            {
                var item = stops[i].Item;
                if (!TravelTimeWindowPolicy.TryConvertToTripTime(item.Date.ToDateTime(item.StartsAt),
                        item.TimeZoneId, zone, out var start)) return default;
                if (start >= gap.Start) break;
                index = i;
            }
            // Before the first visit there is no previous activity to route from.
            if (index < 0) return new(stops[0], null);
        }
        return new(stops[index], index + 1 < stops.Count ? stops[index + 1] : null);
    }
}

internal static class DayNearby
{
    // Proximity in metres, never additional travel time.
    private const double RouteRadius = 300;
    private const double StopRadius = 1000;
    private const double MetresPerDegree = 6371000 * Math.PI / 180;

    public static IReadOnlyList<DayNearbyPlace> Rank(IEnumerable<RecommendationDto> catalog,
        UserEntitlementsDto? grants, TripScheduleDto schedule, DayStop? origin,
        IReadOnlyList<ItineraryRoutePointDto>? route, DayGap? gap, CancellationToken ct, string? city = null,
        bool allJapan = false)
    {
        if (gap is not null)
        {
            var dayCity = ExploreCatalog.Slug(city);
            var matches = new List<DayNearbyPlace>();
            var ids = new HashSet<Guid>();
            var providerIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var place in catalog)
            {
                ct.ThrowIfCancellationRequested();
                if (place.Id == Guid.Empty || place.Provider != "YUKU" || !CatalogAccess.Allows(grants, place)
                    || !allJapan && ExploreCatalog.CityOf(place) != dayCity || !ids.Add(place.Id)
                    || !string.IsNullOrWhiteSpace(place.ProviderPlaceId) && !providerIds.Add(place.ProviderPlaceId)) continue;
                matches.Add(new(place, null));
            }
            return matches.OrderByDescending(row => ExploreCatalog.CityOf(row.Place) == dayCity).ToArray();
        }
        var cityOnly = origin is not { HasCoordinates: true };
        var slug = cityOnly ? ExploreCatalog.Slug(city) : "";
        if (cityOnly && slug.Length == 0) return [];
        var visited = schedule.Items.Where(i => i.RecommendationId.HasValue)
            .Select(i => i.RecommendationId!.Value).ToHashSet();
        var external = schedule.Items.Select(i => i.ProviderPlaceId).OfType<string>()
            .Where(id => !string.IsNullOrWhiteSpace(id)).ToHashSet(StringComparer.Ordinal);
        var path = cityOnly ? null : route ?? [new((double)origin!.Item.Latitude!.Value, (double)origin.Item.Longitude!.Value)];
        var radius = route is null ? StopRadius : RouteRadius;
        var south = path?.Min(p => p.Latitude) - radius / MetresPerDegree;
        var north = path?.Max(p => p.Latitude) + radius / MetresPerDegree;
        var west = path?.Min(p => p.Longitude);
        var east = path?.Max(p => p.Longitude);
        var places = new List<DayNearbyPlace>();
        foreach (var place in catalog)
        {
            ct.ThrowIfCancellationRequested();
            if (place.Id == Guid.Empty || place.Provider != "YUKU" || !CatalogAccess.Allows(grants, place)
                || visited.Contains(place.Id) || place.ProviderPlaceId is { } id && external.Contains(id)
                || place.Latitude is < -90 or > 90 || place.Longitude is < -180 or > 180
                || place.Latitude == 0 && place.Longitude == 0) continue;

            if (path is null)
            {
                if (ExploreCatalog.CityOf(place) == slug) places.Add(new(place, null));
                continue;
            }
            var lat = (double)place.Latitude;
            var lon = (double)place.Longitude;
            var scale = MetresPerDegree * Math.Cos(lat * Math.PI / 180);
            if (lat < south || lat > north || (west - lon) * scale > radius || (lon - east) * scale > radius) continue;
            var distance = DistanceToPath(lat, lon, scale, path);
            if (distance <= radius) places.Add(new(place, distance));
        }
        // Keep the catalog order when there is no point to measure distance from.
        var ranked = cityOnly ? places.AsEnumerable() : places.OrderBy(p => p.DistanceMeters).ThenBy(p => p.Place.Id);
        return ranked
            .DistinctBy(p => p.Place.Id)
            .Where(p => string.IsNullOrWhiteSpace(p.Place.ProviderPlaceId) || external.Add(p.Place.ProviderPlaceId))
            .ToArray();
    }

    // Project each segment onto the local tangent plane centred at the place.
    // Clamping to segment endpoints avoids extending a street past the actual route.
    private static double DistanceToPath(double lat, double lon, double scale, IReadOnlyList<ItineraryRoutePointDto> path)
    {
        var x = (path[0].Longitude - lon) * scale;
        var y = (path[0].Latitude - lat) * MetresPerDegree;
        var best = x * x + y * y;
        for (var i = 1; i < path.Count; i++)
        {
            var nextX = (path[i].Longitude - lon) * scale;
            var nextY = (path[i].Latitude - lat) * MetresPerDegree;
            var dx = nextX - x;
            var dy = nextY - y;
            var lengthSquared = dx * dx + dy * dy;
            var t = lengthSquared == 0 ? 0 : Math.Clamp(-(x * dx + y * dy) / lengthSquared, 0, 1);
            var px = x + t * dx;
            var py = y + t * dy;
            best = Math.Min(best, px * px + py * py);
            x = nextX;
            y = nextY;
        }
        return Math.Sqrt(best);
    }
}
