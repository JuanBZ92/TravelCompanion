using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class ExploreMapLayoutTests
{
    private static ExplorePlace Place(int number, decimal lat = 35, decimal lon = 135, bool locked = false) =>
        new($"key-{number}", number, lat, lon, locked, $"Place {number}", Saved: true);

    [Fact]
    public void Header_offset_preserves_the_panned_view_when_switching_back_to_map()
    {
        var camera = new ExploreCamera(35, 135, 0.0002);
        var native = camera.ShiftForHeader(180);
        var restored = native.ShiftForHeader(-180);
        Assert.Equal(camera.Longitude, restored.Longitude);
        Assert.Equal(camera.Scale, restored.Scale);
        Assert.InRange(Math.Abs(camera.Latitude - restored.Latitude), 0, camera.LatitudeScale);
        Assert.Equal(camera, camera.ShiftForHeader(0));
    }

    [Theory]
    [InlineData(390, 508, 174)]
    [InlineData(390, 508, 232)]
    [InlineData(680, 318, 156)]
    public void City_and_selected_pins_use_the_area_below_floating_filters(double width, double height, double header)
    {
        ExplorePlace[] places = [Place(4, 34.93m, 135.71m), Place(7, 35.06m, 135.83m)];
        var fit = ExploreCamera.Fit(places, width, height - header);
        var native = fit.ShiftForHeader(header);
        foreach (var place in places)
        {
            double ScreenY(ExploreCamera camera) =>
                height / 2 + (camera.Latitude - (double)place.Latitude) / camera.LatitudeScale;
            Assert.InRange(ScreenY(native), header + 38, height - 38);
            var selected = fit.CenterOn(place).ShiftForHeader(header);
            Assert.InRange(Math.Abs(ScreenY(selected) - (height + header) / 2), 0, 1);
        }
    }

    [Fact]
    public void First_frame_rejects_default_region_world_zoom_and_wrong_city_until_the_city_is_rendered()
    {
        var opening = new ExploreMapOpening();
        var tokyo = ExploreCamera.Fit([Place(1, 35.66m, 139.69m), Place(2, 35.72m, 139.77m)], 390, 448);
        Assert.Equal(ExploreMapStage.Waiting, opening.Stage);
        var version = opening.Start(tokyo);
        opening.Complete(version, new(0, 0, 360d / 390), deadline: false);
        opening.Complete(version, tokyo with { Scale = 360d / 390 }, deadline: false);
        opening.Complete(version, tokyo with { Latitude = 35.02, Longitude = 135.78 }, deadline: false);
        opening.Complete(version, tokyo with { Scale = 0 }, deadline: false);
        Assert.Equal(ExploreMapStage.Loading, opening.Stage);
        opening.Complete(version, tokyo with { Latitude = tokyo.Latitude + tokyo.LatitudeScale }, deadline: false);
        Assert.Equal(ExploreMapStage.Ready, opening.Stage);
        opening.Complete(version, null, deadline: true);
        Assert.Equal(ExploreMapStage.Ready, opening.Stage);
    }

    [Fact]
    public void Late_callbacks_from_old_scope_or_theme_cannot_uncover_the_next_map_or_time_it_out()
    {
        var opening = new ExploreMapOpening();
        var target = new ExploreCamera(35, 135, .0001);
        var old = opening.Start(target);
        opening.Reset();
        opening.Complete(old, target, deadline: false);
        Assert.Equal(ExploreMapStage.Waiting, opening.Stage);
        var waitingForLayout = opening.Start(null);
        var current = opening.Start(target);
        opening.Complete(old, target, deadline: false);
        opening.Complete(waitingForLayout, null, deadline: true);
        Assert.True(opening.Pending(current));
        opening.Complete(current, target, deadline: false);
        Assert.Equal(ExploreMapStage.Ready, opening.Stage);
    }

    [Fact]
    public void Offline_deadline_allows_cached_pins_only_with_a_verified_camera_and_retry_recovers()
    {
        var opening = new ExploreMapOpening();
        var target = new ExploreCamera(35, 135, .0001);
        opening.Complete(opening.Start(null), target, deadline: true);
        Assert.Equal(ExploreMapStage.Failed, opening.Stage);
        opening.Reset();
        opening.Complete(opening.Start(target), null, deadline: true);
        Assert.Equal(ExploreMapStage.Failed, opening.Stage);
        opening.Reset();
        var wrong = opening.Start(target);
        opening.Complete(wrong, target with { Longitude = 139 }, deadline: true);
        opening.Complete(wrong, target, deadline: false);
        Assert.Equal(ExploreMapStage.Failed, opening.Stage);
        opening.Reset();
        opening.Complete(opening.Start(target), target, deadline: true);
        Assert.Equal(ExploreMapStage.Ready, opening.Stage);
    }

    [Theory]
    [InlineData(TrialAccessState.NotStarted, true)]
    [InlineData(TrialAccessState.Revoked, false)]
    [InlineData(TrialAccessState.Expired, false)]
    [InlineData(TrialAccessState.NoAccess, false)]
    public async Task Free_exploration_needs_a_current_session_even_without_a_trip(TrialAccessState state, bool allowed)
    {
        var session = new AuthSessionService();
        try
        {
            await session.SaveAsync(new(Guid.NewGuid(), "guest@example.invalid", "Guest", false, "local",
                null, AccessMode: SessionAccessMode.FreeMapPreview,
                TrialAccess: new(true, state, null, null, 0, 0, "EUR", null)));
            Assert.Equal(allowed, ExploreMapLayout.CanRead(session));
            session.ExpireIfCurrent(session.ContextVersion);
            Assert.False(ExploreMapLayout.CanRead(session));
        }
        finally { session.Clear(); }
    }

    [Fact]
    public void Captions_avoid_nearby_markers_and_reappear_when_zooming_in()
    {
        ExplorePlace[] places = [Place(1, 35.003m), Place(2, 35), Place(3, 35, 135.014m)];
        var camera = new ExploreCamera(35, 135, .0001);
        var markers = ExploreMapLayout.Markers(places, null, camera, "Locked");
        Assert.False(markers[0].ShowCaption);
        Assert.True(markers[1].ShowCaption);
        Assert.True(markers[2].ShowCaption);
        Assert.All(ExploreMapLayout.Markers(places, null, camera with { Scale = camera.Scale / 2 }, "Locked"),
            marker => Assert.True(marker.ShowCaption));
    }

    [Fact]
    public void Coincident_pins_preserve_the_list_order_and_use_the_selected_place_without_exposing_locked_data()
    {
        var locked = Place(9, locked: true) with { Title = "Private title" };
        var open = Place(17);
        var other = Place(22);
        var places = ExploreMapLayout.Locations([locked, open, other, open, Place(42, 0, 0), Place(33, 200)]);
        Assert.Equal([9, 17, 22], places.Select(place => place.Number));
        var camera = ExploreCamera.Fit(places, 332, 514);
        var group = Assert.Single(ExploreMapLayout.Markers(places, null, camera, "Pass only"));
        Assert.True(group.Saved);
        Assert.Equal(3, group.Count);
        Assert.Equal(open.Title, group.Label);
        Assert.StartsWith(open.Title, open.AccessibleName);
        Assert.Equal(places, ExploreMapLayout.Choices(places, group, camera));
        var selected = Assert.Single(ExploreMapLayout.Markers(places, locked.Key, camera, "Pass only"));
        Assert.True(selected.Active);
        Assert.True(selected.Locked);
        Assert.False(selected.ShowCaption);
        Assert.False(selected.Saved);
        Assert.Equal("Pass only", selected.Label);
        Assert.DoesNotContain("Private title", locked.AccessibleName);
        Assert.DoesNotContain("Private title", selected.ToString());
    }

    [Fact]
    public void Zoom_resolves_nearby_choices_without_moving_an_address_or_changing_its_label()
    {
        var point = Place(2);
        var nearby = Place(68, 35.001m, 135.001m);
        var far = Place(192, 35.02m, 135.04m);
        ExplorePlace[] places = [point, nearby, far];
        var viewport = new ExploreCamera(35, 135, .0001);
        var pins = ExploreMapLayout.Markers(places, nearby.Key, viewport, "Locked");
        var selected = Assert.Single(pins, marker => marker.Active);
        Assert.True(selected.ShowCaption);
        Assert.Equal(nearby.Latitude, selected.Latitude);
        Assert.Equal(nearby.Longitude, selected.Longitude);
        Assert.Equal([point, nearby], ExploreMapLayout.Choices(places, selected, viewport));
        var zoom = viewport.CenterOn(nearby) with { Scale = viewport.Scale / 10 };
        Assert.Equal(nearby, Assert.Single(ExploreMapLayout.Choices(places, selected, zoom)));
        var filtered = Assert.Single(ExploreMapLayout.Markers([nearby], nearby.Key, zoom, "Locked"));
        Assert.Equal(selected, filtered);
    }

    [Fact]
    public void Nearby_taps_zoom_until_the_native_scale_stops_changing_then_the_cards_wrap()
    {
        var tap = new MarkerZoom();
        var camera = new ExploreCamera(35, 135, .0001);
        Assert.Null(tap.Next(camera, 35, 135, differentLocations: false));
        var closer = tap.Next(camera, 35, 135, differentLocations: true)!.Value;
        Assert.True(closer.Scale < camera.Scale);
        Assert.NotNull(tap.Next(closer, 35, 135, differentLocations: true));
        Assert.Null(tap.Next(closer, 35, 135, differentLocations: true));
        Assert.Equal(0, MarkerZoom.Step(2, 1, 3));
        Assert.Equal(2, MarkerZoom.Step(0, -1, 3));
        tap.Reset();
        Assert.NotNull(tap.Next(closer, 35, 135, differentLocations: true));
    }

    [Theory]
    [InlineData(320, 520)]
    [InlineData(680, 210)]
    [InlineData(357, 137)]
    public void Fit_and_center_keep_coordinates_in_the_visible_area_without_losing_zoom_on_resize(double width, double height)
    {
        ExplorePlace[] rows = [Place(4, 34.93m, 135.71m), Place(7, 35.06m, 135.83m)];
        var fit = ExploreCamera.Fit(rows, width, height);
        Assert.All(rows, point => Assert.True(fit.Contains(point, width, height)));
        var selection = fit.CenterOn(rows[1]);
        Assert.Equal(fit.Scale, selection.Scale);
        Assert.True(selection.Contains(rows[1], height, width));
        Assert.Equal(35.06, selection.Latitude);
        Assert.Equal(135.83, selection.Longitude);
    }

    [Fact]
    public void Repeated_and_filtered_layouts_retain_existing_marker_values_and_truncate_only_the_display_caption()
    {
        var places = Enumerable.Range(1, 200).Select(index => Place(index, 35 + index / 2000m, 135)).ToArray();
        places[0] = places[0] with { Title = "東京都と京都 · 長い名前👩‍👩‍👧‍👦を切らずに" };
        var camera = ExploreCamera.Fit(places, 368, 440);
        var markers = ExploreMapLayout.Markers(places, places[0].Key, camera, "Locked");
        Assert.Equal(200, markers.Count);
        Assert.Equal(markers, ExploreMapLayout.Markers(places, places[0].Key, camera, "Locked"));
        Assert.EndsWith("…", markers[0].Caption);
        Assert.Contains(places[0].Title, markers[0].Label);
        Assert.Single(markers, marker => marker.Active);
        Assert.Equal(200, markers.Select(marker => marker.Key).Distinct().Count());
        Assert.Equal(places[^1].Title, markers[^1].Label);
    }
}
