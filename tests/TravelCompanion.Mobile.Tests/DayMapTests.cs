using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class DayMapTests
{
    private static DayStop Stop(int number, decimal? latitude = 35, decimal? longitude = 135) =>
        new(number, MobileSyncFixture.Item("Visit", 9) with { Latitude = latitude, Longitude = longitude },
            IsPast: false, IsNext: false);

    [Fact]
    public void Empty_map_centers_on_today_hotel_over_city_and_skips_missing_or_zero_coordinates()
    {
        var hotel = new TodayHotelBaseDto("Stay", "", null, 35.05m, 135.3m);
        var bounds = DayMapFrame.Fallback(hotel, "Kyoto", []);
        Assert.Empty(Assert.Single(bounds).Visits);
        var frame = DayMapFrame.For(bounds, 340, 240, null)!.Value;
        Assert.Equal(35.05, frame.Latitude, 5);
        Assert.Equal(135.3, frame.Longitude, 5);
        var center = DayMapFrame.Fallback(hotel with { Latitude = 0, Longitude = 0 }, "Kioto", []);
        Assert.Equal(35.0037, DayMapFrame.For(center, 340, 240, null)!.Value.Latitude, 5);
        Assert.Empty(DayMapFrame.Fallback(hotel with { Longitude = null }, "Unknown", []));
        Assert.Null(DayMapFrame.For(bounds, 0, 0, null));
    }

    [Fact]
    public void Fallback_uses_only_valid_catalog_coordinates_for_the_new_city_without_creating_stops()
    {
        var place = new RecommendationDto(Guid.NewGuid(), Guid.NewGuid(), "Cafe", "Tea", "Nara, Japan",
            "", [], "", 34.68m, 135.8m, 60, null, null, ContentAccessLevel.Free, [], null);
        var bounds = DayMapFrame.Fallback(null, "Nara", [place, place with { Latitude = 200 },
            place with { CitySlug = "osaka", Latitude = 34.69m }]);
        var only = Assert.Single(bounds);
        Assert.Equal(34.68m, only.Latitude);
        Assert.Empty(only.Visits);
        Assert.Empty(DayMapFrame.Fallback(null, "Sendai", [place]));
    }

    [Fact]
    public void Agenda_and_map_use_the_same_visit_numbers_across_gaps_and_repeated_places()
    {
        var first = Stop(1).Item;
        var missing = Stop(2, null).Item with { StartsAt = new(12, 0) };
        var repeated = first with { Id = Guid.NewGuid(), StartsAt = new(17, 0) };
        var otherDay = Stop(1).Item with { Date = first.Date.AddDays(1) };
        var schedule = new TripScheduleDto(Guid.NewGuid(), "Test", "City",
            first.Date, otherDay.Date, [otherDay, repeated, missing, first]);
        var rows = DayAgenda.Build(schedule, first.Date, DateTimeOffset.UnixEpoch);
        var stops = rows.Select(row => row.Stop).OfType<DayStop>().ToArray();
        Assert.Equal([first, missing, repeated], stops.Select(stop => stop.Item));
        Assert.Equal([1, 2, 3], stops.Select(stop => stop.Number));
        var pin = Assert.Single(DayMapMarker.For(stops));
        Assert.Equal([1, 3], pin.Visits.Select(stop => stop.Number));
        Assert.Equal(repeated, DayMapMarker.Selected(stops, repeated.Id)?.Item);
        Assert.False(pin.Contains(otherDay.Id));
    }

    [Theory]
    [InlineData(TrialAccessState.ReadOnly, true)]
    [InlineData(TrialAccessState.Editing, true)]
    [InlineData(TrialAccessState.Revoked, false)]
    [InlineData(TrialAccessState.Expired, false)]
    [InlineData(TrialAccessState.NoAccess, false)]
    public async Task Cached_day_respects_current_session_and_trial_access(TrialAccessState state, bool allowed)
    {
        var session = new AuthSessionService();
        try
        {
            await session.SaveAsync(new(Guid.NewGuid(), "day@example.invalid", "Test", false, "local",
                Guid.NewGuid(), AccessMode: SessionAccessMode.FreeMapPreview,
                TrialAccess: new(true, state, null, null, 0, 0, "EUR", null)));
            Assert.Equal(allowed, DayMapMarker.CanRead(session));
            session.ExpireIfCurrent(session.ContextVersion);
            Assert.False(DayMapMarker.CanRead(session));
        }
        finally { session.Clear(); }
    }

    [Fact]
    public void Missing_or_duplicate_coordinates_never_renumber_the_remaining_visits()
    {
        var first = Stop(1);
        var missing = Stop(2, null);
        var repeated = Stop(3);
        var last = Stop(4, 35.1m);
        DayStop[] stops = [first, missing, repeated, last];
        var markers = DayMapMarker.For(stops);
        Assert.Equal(2, markers.Count);
        Assert.Equal("1·3", markers[0].Numbers(repeated.Item.Id));
        Assert.Equal("4", markers[1].Numbers(repeated.Item.Id));
        Assert.True(markers[0].Contains(repeated.Item.Id));
        Assert.Equal([first, repeated], markers[0].Visits);
        Assert.Equal(missing, DayMapMarker.Selected(stops, missing.Item.Id));
        Assert.Equal(repeated, DayMapMarker.Selected(stops, repeated.Item.Id));
    }

    [Fact]
    public void Selection_tracks_activity_identity_after_an_insert_or_undo_and_falls_back_to_the_next_stop()
    {
        var first = Stop(1) with { IsPast = true };
        var next = Stop(2) with { IsNext = true };
        var selected = Stop(3);
        var renumbered = selected with { Number = 4 };
        DayStop[] inserted = [first, next, Stop(3), renumbered];
        Assert.Equal(renumbered, DayMapMarker.Selected(inserted, selected.Item.Id));
        Assert.Equal("4 +3", Assert.Single(DayMapMarker.For(inserted)).Numbers(selected.Item.Id));
        Assert.Equal(selected, DayMapMarker.Selected([first, next, selected], selected.Item.Id));
        Assert.Equal(next, DayMapMarker.Selected([first, next], selected.Item.Id));
        Assert.Equal(first, DayMapMarker.Selected([first], null));
        Assert.Null(DayMapMarker.Selected([], null));
    }

    [Fact]
    public void Agenda_insertion_and_undo_recalculate_carousel_position_and_marker_numbers_by_visit_id()
    {
        var first = Stop(1).Item;
        var missing = Stop(2, null).Item with { StartsAt = new(12, 0) };
        var repeated = first with { Id = Guid.NewGuid(), StartsAt = new(17, 0) };
        var added = first with { Id = Guid.NewGuid(), StartsAt = new(11, 0) };
        var schedule = new TripScheduleDto(Guid.NewGuid(), "Test", "Kyoto", first.Date, first.Date,
            [repeated, missing, first]);
        DayStop[] Agenda(TripScheduleDto current) => DayAgenda.Build(current, first.Date, DateTimeOffset.UnixEpoch)
            .Select(row => row.Stop).OfType<DayStop>().ToArray();

        var before = Agenda(schedule);
        var inserted = Agenda(schedule with { Items = [repeated, added, missing, first, added] });
        Assert.Equal([first.Id, added.Id, missing.Id, repeated.Id], inserted.Select(stop => stop.Item.Id));
        Assert.Equal(1, DayMapMarker.Position(inserted, added.Id));
        Assert.Equal(2, DayMapMarker.Position(inserted, missing.Id));
        Assert.Equal(3, DayMapMarker.Position(inserted, repeated.Id));
        Assert.Equal(2, DayMapMarker.Position(before, repeated.Id));
        var shared = Assert.Single(DayMapMarker.For(inserted));
        Assert.Equal("1·2·4", shared.Numbers(added.Id));
        Assert.Equal([first.Id, added.Id, repeated.Id], shared.Visits.Select(stop => stop.Item.Id));
        Assert.False(shared.Contains(missing.Id));
        Assert.Equal(3, DayMapMarker.Selected(inserted, missing.Id)?.Number);

        var undone = Agenda(schedule);
        Assert.Equal(2, DayMapMarker.Position(undone, repeated.Id));
        Assert.Equal("1·3", Assert.Single(DayMapMarker.For(undone)).Numbers(repeated.Id));
        Assert.DoesNotContain(DayMapMarker.For(undone), marker => marker.Contains(added.Id));
        Assert.Equal(DayMapMarker.Selected(undone, null), DayMapMarker.Selected(undone, added.Id));
        Assert.Equal(-1, DayMapMarker.Position([], added.Id));
    }

    [Fact]
    public void Nearby_button_moves_to_the_free_corner_on_second_zoom_out_and_returns_on_fit()
    {
        // SM-S948B, density 3.75. Stop 1 projects under the upper-left button.
        Assert.Equal((129d, 0d), DayMapFrame.NearbyOffset([(25.6, 44), (192, 167)], 384, 334, 231, 48, 12));
        Assert.Equal((0d, 0d), DayMapFrame.NearbyOffset([(102, 117), (282, 279)], 384, 334, 231, 48, 12));
    }

    [Fact]
    public void Nearby_button_clears_both_corners_and_stacked_pins_in_screen_order()
    {
        Assert.Equal((0d, 117d), DayMapFrame.NearbyOffset([(192, 101), (190, 38)], 384, 334, 231, 48, 12));
    }

    [Fact]
    public void Nearby_button_does_not_move_onto_zoom_or_off_a_short_map()
    {
        Assert.Equal((0d, 56d), DayMapFrame.NearbyOffset([(18, 40)], 384, 160, 231, 48, 12));
        Assert.Equal((0d, 0d), DayMapFrame.NearbyOffset([(180, 36)], 320, 102, 290, 48, 12));
    }

    [Theory]
    [InlineData(384, 334, 60)]  // Samsung, 12 dp margin + 48 dp button
    [InlineData(384, 334, 88)]  // wrapped label
    [InlineData(320, 132, 60)]  // short map
    [InlineData(292, 180, 88)]  // cards alongside the map
    public void Kyoto_day_keeps_both_markers_between_nearby_and_cards(double width, double height, double buttonBottom)
    {
        var points = DayMapMarker.For([Stop(1, 35.014m, 135.748m), Stop(2, 35.005m, 135.760m)]);
        var frame = DayMapFrame.For(points, width, height, null, buttonBottom)!.Value;
        var visible = height - frame.NearbyInset;

        Assert.All(points, point =>
        {
            var y = frame.NearbyInset + visible * (.5 + (frame.Latitude - (double)point.Latitude) / frame.LatitudeSpan);
            Assert.InRange(y, buttonBottom + 24, height - 24);
        });
        Assert.Equal(35.0095, frame.Latitude, 6);
        Assert.Equal(135.754, frame.Longitude, 6);
    }

    [Fact]
    public void Opening_suggestions_releases_button_space_and_returning_preserves_the_selected_stop()
    {
        var first = Stop(1, 35.014m, 135.748m);
        var points = DayMapMarker.For([first, Stop(2, 35.005m, 135.760m)]);
        var before = DayMapFrame.For(points, 384, 334, null, 60)!.Value;
        var sheet = DayMapFrame.For(points, 384, 154, null)!.Value;
        Assert.Equal(0, sheet.NearbyInset);
        var selected = DayMapFrame.For(points, 384, 334, first.Item.Id, 60)!.Value;
        Assert.Equal(60, selected.NearbyInset);
        Assert.Equal(35.014, selected.Latitude);
        Assert.Equal(135.748, selected.Longitude);
        Assert.Equal(before, DayMapFrame.For(points, 384, 334, null, 60));
    }

    [Fact]
    public void Oversized_overlay_cannot_consume_the_entire_camera()
    {
        var frame = DayMapFrame.For(DayMapMarker.For([Stop(1)]), 320, 110, null, 120)!.Value;
        Assert.True(frame.NearbyInset <= 110 - 48);
        Assert.True(frame.LatitudeSpan > 0 && double.IsFinite(frame.LatitudeSpan));
    }

    [Theory]
    [InlineData(412, 192)]
    [InlineData(372, 380)]
    public void Adjacent_Kyoto_stops_have_room_for_both_pins_above_the_sheet(double width, double height)
    {
        var points = DayMapMarker.For([Stop(1, 35.0045m, 135.7696m), Stop(2, 35.0045m, 135.7704m)]);
        var frame = DayMapFrame.For(points, width, height, null)!.Value;
        var gap = Math.Abs((double)(points[1].Longitude - points[0].Longitude)) * width / frame.LongitudeSpan;
        Assert.InRange(gap, 48, width - 96);
        var withButton = DayMapFrame.For(points, width, height, null, 60)!.Value;
        Assert.Equal(frame.LongitudeSpan, withButton.LongitudeSpan);
    }

    [Theory]
    [InlineData(372, 380)]
    [InlineData(408, 172)]
    [InlineData(320, 132)]
    public void Frame_changes_for_an_added_place_then_returns_to_the_original_extent_on_undo(double width, double height)
    {
        var first = Stop(1, 35.01m, 135.72m);
        var second = Stop(2, 35.03m, 135.74m);
        var added = Stop(3, 35.12m, 135.77m);
        var missing = Stop(4, null);
        var original = DayMapMarker.For([first, second]);
        var inserted = DayMapMarker.For([first, second, added, missing]);
        var before = DayMapFrame.For(original, width, height, null)!.Value;
        var after = DayMapFrame.For(inserted, width, height, null)!.Value;
        Assert.True(after.LatitudeSpan > before.LatitudeSpan);
        Assert.All(inserted, point =>
        {
            var x = Math.Abs((double)point.Longitude - after.Longitude) * width / after.LongitudeSpan;
            var y = Math.Abs((double)point.Latitude - after.Latitude) * height / after.LatitudeSpan;
            Assert.True(x <= width / 2 - 48);
            Assert.True(y <= height / 2 - 24);
        });
        var focus = DayMapFrame.For(inserted, width, height, added.Item.Id)!.Value;
        Assert.Equal((double)added.Item.Latitude!.Value, focus.Latitude);
        Assert.Equal((double)added.Item.Longitude!.Value, focus.Longitude);
        Assert.Equal(after, DayMapFrame.For(inserted, width, height, missing.Item.Id));
        Assert.Equal(before, DayMapFrame.For(original, width, height, added.Item.Id));
        Assert.Null(DayMapFrame.For(DayMapMarker.For([missing]), width, height, missing.Item.Id));
        Assert.Null(DayMapFrame.For(inserted, width, 0, added.Item.Id));
    }

    [Fact]
    public void Invalid_or_placeholder_coordinates_never_produce_a_pin_or_an_invented_destination()
    {
        DayStop[] stops = [Stop(1, null), Stop(2, 35, null), Stop(3, 0, 0), Stop(4, 91), Stop(5, 35, -181)];
        Assert.Empty(DayMapMarker.For(stops));
        Assert.All(stops, stop => Assert.False(stop.HasDestination));
        var address = stops[0] with { Item = stops[0].Item with { Address = "Museum street" } };
        Assert.True(address.HasDestination);
        Assert.False(address.HasCoordinates);
        Assert.True(Stop(6, 0, 135).HasCoordinates);
    }

    [Fact]
    public void Marker_opens_confirmed_reservations_flights_and_lodging_but_only_selects_regular_activities()
    {
        var stop = Stop(1);
        Assert.False(stop.IsReservation);
        Assert.True((stop with { Item = stop.Item with { PlanningKind = ScheduleItemKind.ConfirmedReservation } }).IsReservation);
        Assert.True((stop with { Item = stop.Item with { Type = ReservationType.Flight } }).IsReservation);
        Assert.True((stop with { Item = stop.Item with { Type = ReservationType.Lodging } }).IsReservation);
        Assert.False((stop with { Item = stop.Item with { PlanningKind = ScheduleItemKind.Recommendation } }).IsReservation);
    }
}
