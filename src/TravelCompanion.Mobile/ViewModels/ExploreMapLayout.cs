using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

// Native markers never retain a recommendation or photo.
internal sealed record ExploreMarker(string Key, decimal Latitude, decimal Longitude,
    string Name, bool Locked, bool Saved, bool Active, int Count, bool ShowCaption)
{
    public string Label => Name;
    public string Caption
    {
        get
        {
            var boundaries = System.Globalization.StringInfo.ParseCombiningCharacters(Name);
            return boundaries.Length <= 15 ? Name : Name[..boundaries[14]] + "…";
        }
    }
}

// A span changes with the viewport. Longitude degrees per logical pixel keep the same map scale.
internal readonly record struct ExploreCamera(double Latitude, double Longitude, double Scale)
{
    internal double LatitudeScale => Scale * Math.Max(.05, Math.Cos(Latitude * Math.PI / 180d));

    internal static ExploreCamera Fit(IReadOnlyList<ExplorePlace> places, double width, double height)
    {
        var north = (double)places.Max(place => place.Latitude);
        var south = (double)places.Min(place => place.Latitude);
        var east = (double)places.Max(place => place.Longitude);
        var west = (double)places.Min(place => place.Longitude);
        var center = new ExploreCamera((south + north) / 2, (west + east) / 2, 1);
        var horizontal = Math.Max(width * .46, width - 112);
        var vertical = Math.Max(height * .46, height - 108);
        return center with { Scale = Math.Max(.014 / Math.Min(horizontal, vertical),
            Math.Max((east - west) / horizontal, (north - south) / (vertical * center.LatitudeScale))) };
    }

    internal ExploreCamera CenterOn(ExplorePlace place) =>
        this with { Latitude = (double)place.Latitude, Longitude = (double)place.Longitude };

    internal bool Overlaps(decimal latitude, decimal longitude, decimal otherLatitude, decimal otherLongitude) =>
        Math.Abs((double)(latitude - otherLatitude)) <= 32 * LatitudeScale
        && Math.Abs((double)(longitude - otherLongitude)) <= 32 * Scale;

    internal ExploreCamera ShiftForHeader(double height) =>
        this with { Latitude = Latitude + LatitudeScale * height / 2 };

    internal bool Contains(ExplorePlace place, double width, double height) =>
        Math.Abs((double)place.Latitude - Latitude) <= LatitudeScale * Math.Max(height / 4, height / 2 - 38)
        && Math.Abs((double)place.Longitude - Longitude) <= Scale * Math.Max(width / 4, width / 2 - 38);
}

// MapKit and Google have different zoom limits at each location. A second tap after
// the camera stopped zooming must still reach every place at that position.
internal sealed class MarkerZoom
{
    private (decimal Lat, decimal Lon, double Scale)? _attempt;

    public void Reset() => _attempt = null;

    public ExploreCamera? Next(ExploreCamera camera, decimal latitude, decimal longitude, bool differentLocations)
    {
        if (!differentLocations || camera.Scale <= 0 ||
            _attempt is { } last && last.Lat == latitude && last.Lon == longitude
                && Math.Abs(last.Scale - camera.Scale) < last.Scale * .05)
            return null;
        _attempt = (latitude, longitude, camera.Scale);
        return new((double)latitude, (double)longitude, camera.Scale / 4);
    }

    public static int Step(int current, int offset, int count) => (current + count + offset) % count;
}

internal enum ExploreMapStage { Waiting, Loading, Ready, Failed }

// Google Maps can report a frame for the previous city, or no frame at all while offline.
internal sealed class ExploreMapOpening
{
    private int _version;
    internal ExploreMapStage Stage { get; private set; }
    internal ExploreCamera? Target { get; private set; }

    internal void Reset()
    {
        Stage = ExploreMapStage.Waiting;
        Target = null;
    }

    internal int Start(ExploreCamera? target)
    {
        Stage = ExploreMapStage.Loading;
        Target = target;
        return ++_version;
    }

    internal bool Pending(int version) => version == _version && Stage == ExploreMapStage.Loading;

    internal void Complete(int version, ExploreCamera? actual, bool deadline)
    {
        if (!Pending(version)) return;
        // Allow subpixel rounding and the Mercator offset of the bounds' center.
        if (Target is { } target && actual is { Scale: > 0 } camera
            && Math.Abs(target.Latitude - camera.Latitude) <= target.LatitudeScale * 8
            && Math.Abs(target.Longitude - camera.Longitude) <= target.Scale * 8
            && camera.Scale >= target.Scale / 2 && camera.Scale <= target.Scale * 2)
            Stage = ExploreMapStage.Ready;
        else if (deadline)
            Stage = ExploreMapStage.Failed;
    }
}

internal static class ExploreMapLayout
{
    public static bool CanRead(AuthSessionService session) =>
        session.HasSession && session.HasKnownValidAccess && !session.MustChangePassword &&
        !(session.IsTrial && session.TrialState is TrialAccessState.Expired or TrialAccessState.Revoked or TrialAccessState.NoAccess);

    public static ExplorePlace[] Locations(IReadOnlyList<ExplorePlace> rows) =>
        rows.Where(place => !string.IsNullOrWhiteSpace(place.Key)
            && place.Latitude is > -90 and < 90 && place.Longitude is >= -180 and <= 180
            && (place.Latitude != 0 || place.Longitude != 0))
            .DistinctBy(place => place.Key).ToArray();

    public static IReadOnlyList<ExploreMarker> Markers(IReadOnlyList<ExplorePlace> places, string? selectedKey,
        ExploreCamera camera, string lockedTitle)
    {
        var groups = places.GroupBy(place => (place.Latitude, place.Longitude)).ToArray();
        var markers = new List<ExploreMarker>(groups.Length);
        // Avoid drawing captions over nearby pins. The selected place always wins.
        var cells = new Dictionary<(int X, int Y), List<(decimal Latitude, decimal Longitude)>>();
        (int X, int Y) Cell(decimal lat, decimal lng) =>
            ((int)Math.Floor((double)lng / (camera.Scale * 112)), (int)Math.Floor((double)lat / (camera.LatitudeScale * 60)));
        foreach (var group in groups)
        {
            var cell = Cell(group.Key.Latitude, group.Key.Longitude);
            if (!cells.TryGetValue(cell, out var positions)) cells[cell] = positions = [];
            positions.Add(group.Key);
        }
        bool Isolated(ExplorePlace place)
        {
            var (col, row) = Cell(place.Latitude, place.Longitude);
            for (var x = col - 1; x <= col + 1; x++)
                for (var y = row - 1; y <= row + 1; y++)
                {
                    if (!cells.TryGetValue((x, y), out var positions)) continue;
                    foreach (var (latitude, longitude) in positions)
                    {
                        if (latitude == place.Latitude && longitude == place.Longitude) continue;
                        var dx = Math.Abs((double)(longitude - place.Longitude)) / camera.Scale;
                        var dy = (double)(place.Latitude - latitude) / camera.LatitudeScale;
                        // Caption extends 56 dp to each side, 20–40 dp below the point.
                        if (dx < 112 && Math.Abs(dy) < 20 || dx < 76 && dy is > 0 and < 60) return false;
                    }
                }
            return true;
        }
        foreach (var group in groups)
        {
            var place = group.FirstOrDefault(row => row.Key == selectedKey)
                ?? group.FirstOrDefault(row => !row.Locked) ?? group.First();
            var active = place.Key == selectedKey;
            markers.Add(new(place.Key, place.Latitude, place.Longitude,
                place.Locked ? lockedTitle : place.Title, place.Locked, !place.Locked && place.Saved, active,
                group.Count(), !place.Locked && (active || Isolated(place))));
        }
        return markers;
    }

    public static ExplorePlace[] Choices(IReadOnlyList<ExplorePlace> places, ExploreMarker marker, ExploreCamera camera) =>
        places.Where(place => camera.Overlaps(marker.Latitude, marker.Longitude, place.Latitude, place.Longitude)).ToArray();
}
