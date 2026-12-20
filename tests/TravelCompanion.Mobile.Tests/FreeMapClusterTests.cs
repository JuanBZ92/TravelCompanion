using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

public class FreeMapClusterTests
{
    private static FreeMapMarkerDto Pin(string key, decimal lat, decimal lon, FreeMapMarkerAccess access = FreeMapMarkerAccess.Locked)
        => new(key, lat, lon, access, null);

    [Fact]
    public void Clusters_use_real_anchors_and_split_at_higher_zoom()
    {
        FreeMapMarkerDto[] markers = [Pin("a", 35, 135), Pin("b", 35.001m, 135.001m), Pin("c", 35.03m, 135.03m)];
        var groups = FreeMapClusters.Group(markers, null, .08, .08, 360, 420);
        Assert.Equal(2, groups.Count);
        Assert.Equal(new FreeMapCluster(markers[0], 2, true), groups[0]);
        Assert.Equal(new FreeMapCluster(markers[2]), groups[1]);
        var zoom = FreeMapClusters.Group(markers, null, .003, .003, 360, 420);
        Assert.Equal(3, zoom.Count);
        Assert.All(zoom, group => Assert.Equal(1, group.Count));
    }

    [Fact]
    public void Coincident_pins_can_be_browsed_without_a_zoom_loop_and_selection_stays_out_of_groups()
    {
        FreeMapMarkerDto[] markers = [Pin("a", 35, 135), Pin("b", 35, 135), Pin("c", 35, 135),
            Pin("free", 35, 135, FreeMapMarkerAccess.Unlocked)];
        var groups = FreeMapClusters.Group(markers, "b", .001, .001, 360, 420);
        Assert.Equal(new FreeMapCluster(markers[0], 2, false, BadgeBelowAnchor: true), groups[0]);
        Assert.Equal(new FreeMapCluster(markers[1]), groups[1]);
        Assert.Equal(new FreeMapCluster(markers[3]), groups[2]);
        Assert.Equal(markers.Length, groups.Sum(group => group.Count));
        Assert.Single(FreeMapClusters.Group(markers[..3], null, .001, .001, 360, 420));
        Assert.Empty(FreeMapClusters.Group([], null, .001, .001, 360, 420));
    }

    [Fact]
    public void Mixed_map_moves_only_the_badge_and_restores_its_anchor_when_zoom_separates_the_stops()
    {
        FreeMapMarkerDto[] pins = [Pin("a", 35, 135), Pin("b", 35, 135.0001m),
            Pin("free", 35.001m, 135.002m, FreeMapMarkerAccess.Unlocked)];
        var group = FreeMapClusters.Group(pins, null, .08, .08, 400, 400)[0];
        Assert.Equal(new FreeMapCluster(pins[0], 2, CanZoom: true, BadgeBelowAnchor: true), group);
        var zoom = FreeMapClusters.Group(pins, null, .008, .008, 400, 400)[0];
        Assert.Equal(new FreeMapCluster(pins[0], 2, CanZoom: true), zoom);
        Assert.False(FreeMapClusters.Group(pins[..2], null, .08, .08, 400, 400)[0].BadgeBelowAnchor);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    public void Missing_layout_or_camera_does_not_invent_coordinates(double span, double width)
    {
        FreeMapMarkerDto[] markers = [Pin("a", 35, 135), Pin("b", 35, 135)];
        Assert.Equal(markers, FreeMapClusters.Group(markers, null, span, span, width, 400).Select(g => g.Marker));
    }

    [Theory]
    [InlineData(412, 502)]
    [InlineData(412, 380)]
    [InlineData(320, 290)]
    public void Measured_map_row_leaves_room_above_northern_anchor(double width, double height)
    {
        const double northKm = 4.06;
        var radius = Platforms.Android.FreeMapViewport.FitHeader(4.7, northKm, width, height, 0);
        var pinTop = height / 2 - northKm * Math.Min(width, height) / (2 * radius) - 48;
        Assert.True(pinTop >= 7.99);
    }
}
