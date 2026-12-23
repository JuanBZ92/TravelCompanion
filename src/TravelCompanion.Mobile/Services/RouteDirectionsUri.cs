using System.Globalization;
using System.Text;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed record RouteOriginOption(string Kind, string Label, string Query,
    string? PlaceId = null, Guid? ActivityId = null, decimal? Latitude = null, decimal? Longitude = null)
{
    public override string ToString() => Label;
}

public static class RouteDirectionsUri
{
    private static readonly RouteOriginOption Traveler = new("CurrentLocation", "", "");

    internal static bool HasCoordinates(decimal? latitude, decimal? longitude) =>
        latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180 && (latitude != 0 || longitude != 0);

    internal static bool HasDestination(TodayHotelBaseDto hotel) =>
        HasCoordinates(hotel.Latitude, hotel.Longitude) || !string.IsNullOrWhiteSpace(hotel.Address)
        || !string.IsNullOrWhiteSpace(hotel.Name) || !string.IsNullOrWhiteSpace(hotel.ProviderPlaceId);

    internal static Uri ForHotel(TodayHotelBaseDto hotel, GeoPointDto? current) =>
        Directions(Query(hotel.Latitude, hotel.Longitude, Parts(hotel.Name, hotel.Address)), hotel.ProviderPlaceId,
            Traveler, null, current);

    internal static Uri ForStop(ScheduleItemDto destination, GeoPointDto? current) =>
        Directions(Query(destination.Latitude, destination.Longitude,
            Parts(destination.LocationName, destination.Address, destination.City)), destination.ProviderPlaceId,
            Traveler, null, current);

    public static Uri Create(ScheduleItemDto destination, RouteOriginOption origin, string mode, GeoPointDto? current = null) =>
        Directions(Query(destination.Latitude, destination.Longitude,
            Parts(destination.LocationName, destination.Address, destination.City, destination.Title)),
            destination.ProviderPlaceId, origin, mode, current);

    private static string Parts(params string?[] values) =>
        string.Join(", ", values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value!.Trim()).Distinct());

    private static Uri Directions(string target, string? placeId, RouteOriginOption origin, string? mode, GeoPointDto? current)
    {
        var url = $"https://www.google.com/maps/dir/?api=1&destination={Encoded(target, 600)}";
        if (!string.IsNullOrWhiteSpace(placeId) && Uri.EscapeDataString(placeId.Trim()).Length <= 256)
            url += "&destination_place_id=" + Uri.EscapeDataString(placeId.Trim());
        var originQuery = origin.Kind == "CurrentLocation"
            ? current is null ? null : Query(current.Latitude, current.Longitude, "")
            : Query(origin.Latitude, origin.Longitude, origin.Query);
        if (!string.IsNullOrWhiteSpace(originQuery)) url += "&origin=" + Encoded(originQuery, 600);
        if (!string.IsNullOrWhiteSpace(origin.PlaceId) && !string.IsNullOrWhiteSpace(originQuery) && Uri.EscapeDataString(origin.PlaceId).Length <= 256)
            url += "&origin_place_id=" + Uri.EscapeDataString(origin.PlaceId);
        if (mode is not null)
            url += "&travelmode=" + (mode switch { "TRANSIT" => "transit", "DRIVE" => "driving", _ => "walking" });
        return new Uri(url);
    }

    private static string Query(decimal? latitude, decimal? longitude, string fallback) => HasCoordinates(latitude, longitude)
        ? string.Create(CultureInfo.InvariantCulture, $"{latitude},{longitude}") : fallback;

    private static string Encoded(string value, int maxLength)
    {
        // Maps URLs have a 2,048 character limit. Keep complete UTF-8 characters and escape sequences.
        var encoded = new StringBuilder();
        foreach (var rune in value.EnumerateRunes())
        {
            var part = Uri.EscapeDataString(rune.ToString());
            if (encoded.Length + part.Length > maxLength) break;
            encoded.Append(part);
        }
        return encoded.ToString();
    }
}
