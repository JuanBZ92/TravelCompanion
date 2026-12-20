using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

internal readonly record struct FreeMapCluster(FreeMapMarkerDto Marker, int Count = 1, bool CanZoom = false,
    bool BadgeBelowAnchor = false);

internal static class FreeMapClusters
{
    // Use real coordinates as anchors, independent of pan. One bucket per badge-sized
    // rectangle, looking into neighbouring buckets to avoid seams at the boundaries.
    public static IReadOnlyList<FreeMapCluster> Group(IReadOnlyList<FreeMapMarkerDto> markers,
        string? selectedKey, double latitudeSpan, double longitudeSpan, double width, double height)
    {
        var result = new List<FreeMapCluster>(markers.Count);
        if (latitudeSpan <= 0 || longitudeSpan <= 0 || width <= 0 || height <= 0)
            return markers.Select(marker => new FreeMapCluster(marker)).ToList();

        var cells = new Dictionary<(int X, int Y), int>();
        var latStep = latitudeSpan * 48 / height;
        var lonStep = longitudeSpan * 72 / width;
        foreach (var marker in markers)
        {
            if (marker.Access != FreeMapMarkerAccess.Locked || marker.MarkerKey == selectedKey)
            {
                result.Add(new(marker));
                continue;
            }

            var x = (int)Math.Floor((double)marker.Longitude / lonStep);
            var y = (int)Math.Floor((double)marker.Latitude / latStep);
            var match = -1;
            for (var dx = -1; dx <= 1 && match < 0; dx++)
            for (var dy = -1; dy <= 1; dy++)
            {
                if (!cells.TryGetValue((x + dx, y + dy), out var index)) continue;
                var anchor = result[index].Marker;
                if (Math.Abs((double)(marker.Latitude - anchor.Latitude)) >= latStep ||
                    Math.Abs((double)(marker.Longitude - anchor.Longitude)) >= lonStep) continue;
                match = index;
                break;
            }

            if (match < 0)
            {
                cells[(x, y)] = result.Count;
                result.Add(new(marker));
                continue;
            }
            var cluster = result[match];
            var separated = cluster.Marker.Latitude != marker.Latitude || cluster.Marker.Longitude != marker.Longitude;
            result[match] = cluster with { Count = cluster.Count + 1, CanZoom = cluster.CanZoom || separated };
        }
        // Free pins point at the coordinate from above. A nearby count can use
        // the other side of its real anchor without moving the zoom target.
        var free = markers.Where(m => m.Access == FreeMapMarkerAccess.Unlocked).ToArray();
        if (free.Length == 0) return result;
        for (var i = 0; i < result.Count; i++)
        {
            var group = result[i];
            if (group.Count < 2) continue;
            var above = 0d;
            var below = 0d;
            foreach (var pin in free)
            {
                var dx = (double)(pin.Longitude - group.Marker.Longitude) * width / longitudeSpan;
                if (Math.Abs(dx) >= 60) continue;
                var bottom = (double)(group.Marker.Latitude - pin.Latitude) * height / latitudeSpan;
                var top = bottom - 48;
                above += Math.Max(0, Math.Min(bottom, 0) - Math.Max(top, -42));
                below += Math.Max(0, Math.Min(bottom, 42) - Math.Max(top, 0));
            }
            if (below < above) result[i] = group with { BadgeBelowAnchor = true };
        }
        return result;
    }
}
