using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed record DayStop(int Number, ScheduleItemDto Item, bool IsPast, bool IsNext)
{
    public bool HasCoordinates => Item.Latitude is >= -90 and <= 90 && Item.Longitude is >= -180 and <= 180
        && (Item.Latitude != 0 || Item.Longitude != 0);
    public bool HasDestination => HasCoordinates || !string.IsNullOrWhiteSpace(Item.Address)
        || !string.IsNullOrWhiteSpace(Item.LocationName);
    public bool IsReservation => Item.IsConfirmedReservation || Item.Type is ReservationType.Lodging or ReservationType.Flight
        || Item.Flexibility == ItineraryFlexibility.ConfirmedReservation;
}

// Coordinates identify a marker, never a visit. The carousel keeps every stop,
// including visits without a pin. No synthetic offset is added to a real address.
internal sealed record DayMapMarker(decimal Latitude, decimal Longitude, IReadOnlyList<DayStop> Visits)
{
    public static bool CanRead(AuthSessionService session) => session.HasSession && session.HasKnownValidAccess
        && session.CurrentTripId.HasValue && !session.MustChangePassword
        && (!session.IsTrial || (session.TrialState is TrialAccessState.NotStarted or TrialAccessState.Editing or TrialAccessState.ReadOnly)
            && (session.FreePolicy == FreeAccessPolicy.PersistentFree || session.TrialDraftExpiresAtUtc is not { } end || end > DateTimeOffset.UtcNow));

    public bool Contains(Guid? id) => Visits.Any(stop => stop.Item.Id == id);
    public string Numbers(Guid? activeId) => Visits.Count <= 3
        ? string.Join("·", Visits.Select(stop => stop.Number))
        : $"{(Visits.FirstOrDefault(stop => stop.Item.Id == activeId) ?? Visits[0]).Number} +{Visits.Count - 1}";

    public static IReadOnlyList<DayMapMarker> For(IReadOnlyList<DayStop> stops) => stops
        .Where(stop => stop.HasCoordinates)
        .GroupBy(stop => (Latitude: stop.Item.Latitude!.Value, Longitude: stop.Item.Longitude!.Value))
        .Select(group => new DayMapMarker(group.Key.Latitude, group.Key.Longitude, group.ToArray()))
        .ToArray();

    public static int Position(IReadOnlyList<DayStop> stops, Guid? activeId)
    {
        var next = -1;
        for (var index = 0; index < stops.Count; index++)
        {
            if (stops[index].Item.Id == activeId) return index;
            if (next < 0 && stops[index].IsNext) next = index;
        }
        return next >= 0 || stops.Count == 0 ? next : 0;
    }

    public static DayStop? Selected(IReadOnlyList<DayStop> stops, Guid? activeId)
    {
        var index = Position(stops, activeId);
        return index < 0 ? null : stops[index];
    }
}

// Native insets and the map span must refer to the same usable rectangle.
internal readonly record struct DayMapFrame(double Latitude, double Longitude, double LatitudeSpan, double LongitudeSpan,
    double NearbyInset)
{
    // Bounds only. Never create an itinerary stop or a selectable recommendation from these points.
    internal static IReadOnlyList<DayMapMarker> Fallback(TodayHotelBaseDto? hotel, string city,
        IEnumerable<RecommendationDto> catalog)
    {
        if (hotel is not null && RouteDirectionsUri.HasCoordinates(hotel.Latitude, hotel.Longitude))
            return [new(hotel.Latitude!.Value, hotel.Longitude!.Value, [])];
        var slug = ExploreCatalog.Slug(city);
        if (slug.Length == 0) return [];
        if (TripAppearance.KnownCityCenter(slug) is { } center)
        {
            var lat = (decimal)center.Latitude;
            var lon = (decimal)center.Longitude;
            return [new(lat - .01m, lon - .01m, []), new(lat + .01m, lon + .01m, [])];
        }
        return catalog.Where(place => ExploreCatalog.CityOf(place) == slug
                && RouteDirectionsUri.HasCoordinates(place.Latitude, place.Longitude))
            .Select(place => new DayMapMarker(place.Latitude, place.Longitude, [])).ToArray();
    }

    // After a gesture, move only the overlay. Try both top corners before dropping
    // below a pin. Coordinates and offsets are relative to the exposed map, in dp.
    public static (double X, double Y) NearbyOffset(IReadOnlyList<(double X, double Y)> pins,
        double width, double height, double buttonWidth, double buttonHeight, double margin)
    {
        const double clearance = 28; // Half a 48 dp marker plus 4 dp.
        var right = Math.Max(0, width - 2 * margin - buttonWidth);
        var ordered = pins.OrderBy(pin => pin.Y).ToArray();
        double Drop(double x)
        {
            var top = margin;
            foreach (var pin in ordered)
            {
                if (pin.X + clearance <= x || pin.X - clearance >= x + buttonWidth ||
                    pin.Y + clearance <= top || pin.Y - clearance >= top + buttonHeight) continue;
                top = pin.Y + clearance;
            }
            // Keep the bottom clear for attribution and the native zoom controls.
            var reserve = x + buttonWidth > width - 60 ? 112 : 40;
            return top + buttonHeight <= height - reserve ? top - margin : double.PositiveInfinity;
        }

        var leftDrop = Drop(margin);
        if (leftDrop == 0) return default;
        var rightDrop = Drop(margin + right);
        if (rightDrop < leftDrop) return (right, rightDrop);
        return double.IsFinite(leftDrop) ? (0, leftDrop) : default;
    }

    public static DayMapFrame? For(IReadOnlyList<DayMapMarker> markers, double width, double height, Guid? focus,
        double nearbyBottom = 0)
    {
        if (markers.Count == 0 || width <= 0 || height <= 0) return null;
        // Leave at least one 48 dp marker and 4 dp of clearance on either side.
        const double pinClearance = 56;
        var top = Math.Clamp(nearbyBottom, 0, Math.Max(0, height - pinClearance));
        var usableHeight = height - top;
        var active = focus.HasValue ? markers.FirstOrDefault(marker => marker.Contains(focus)) : null;
        var south = (double)(active?.Latitude ?? markers.Min(m => m.Latitude));
        var north = (double)(active?.Latitude ?? markers.Max(m => m.Latitude));
        var west = (double)(active?.Longitude ?? markers.Min(m => m.Longitude));
        var east = (double)(active?.Longitude ?? markers.Max(m => m.Longitude));
        var latitude = (south + north) / 2;
        var correction = Math.Max(.05, Math.Cos(latitude * Math.PI / 180));
        // Keep the 48 dp pins away from the zoom buttons and the attribution.
        var horizontal = Math.Max(width * .46, width - 152);
        var verticalPadding = Math.Clamp(usableHeight * .54, pinClearance, 108);
        var vertical = Math.Max(1, usableHeight - verticalPadding);
        // A wide minimum span hid adjacent suggestions in the short map above the sheet.
        // Keep neighborhood context for one stop, zoom in when several pins are close.
        var minimumSpan = north == south && east == west ? .006 : .002;
        var scale = Math.Max(minimumSpan / Math.Min(width, height),
            Math.Max((east - west) / horizontal, (north - south) / (vertical * correction)));
        return new(latitude, (west + east) / 2, Math.Min(179, usableHeight * correction * scale),
            Math.Min(359, width * scale), top);
    }
}
