using System.Globalization;
using System.Text;
using TravelCompanion.Shared;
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
        || !string.IsNullOrWhiteSpace(hotel.Name);

    internal static Uri ForHotel(TodayHotelBaseDto hotel, GeoPointDto? current,
        Func<Guid, string?>? resolve = null) =>
        HotelDirections(hotel, Traveler, null, current, resolve);

    internal static Uri ForRecommendation(RecommendationDto recommendation) =>
        Directions(Query(recommendation.Latitude, recommendation.Longitude,
            Parts(recommendation.Title, recommendation.Neighborhood)), recommendation.ProviderPlaceId,
            Traveler, null, null);

    internal static Uri ForSearch(string query, string? providerPlaceId)
    {
        var url = "https://www.google.com/maps/search/?api=1&query=" + Encoded(query, 1600);
        if (ExternalId(providerPlaceId) is { } id) url += "&query_place_id=" + Uri.EscapeDataString(id);
        return new(url);
    }

    private static Uri HotelDirections(TodayHotelBaseDto hotel, RouteOriginOption origin, string? mode,
        GeoPointDto? current, Func<Guid, string?>? resolve)
    {
        var id = hotel.ProviderPlaceId?.Trim();
        if (id?.StartsWith("yuku:", StringComparison.OrdinalIgnoreCase) == true)
            id = Guid.TryParse(id.AsSpan(5), out var key) ? resolve?.Invoke(key) : null;
        id = ExternalId(id);
        var label = id is not null && !string.IsNullOrWhiteSpace(hotel.Name)
            ? hotel.Name.Trim() : Parts(hotel.Name, hotel.Address);
        return Directions(label.Length > 0 ? label : Query(hotel.Latitude, hotel.Longitude, ""),
            id, origin, mode, current);
    }

    internal static TodayHotelBaseDto Stay(ScheduleItemDto item) =>
        new(string.IsNullOrWhiteSpace(item.LocationName) ? item.Title : item.LocationName,
            item.Address, item.ProviderPlaceId, item.Latitude, item.Longitude);

    internal static Uri ForStop(ScheduleItemDto destination, GeoPointDto? current, Func<Guid, string?>? resolve = null) =>
        destination.Type == ReservationType.Lodging ? ForHotel(Stay(destination), current, resolve)
        : Directions(Query(destination.Latitude, destination.Longitude,
            Parts(destination.LocationName, destination.Address, destination.City)), destination.ProviderPlaceId,
            Traveler, null, current);

    public static Uri Create(ScheduleItemDto destination, RouteOriginOption origin, string mode, GeoPointDto? current = null) =>
        destination.Type == ReservationType.Lodging ? HotelDirections(Stay(destination), origin, mode, current, null)
        : Directions(Query(destination.Latitude, destination.Longitude,
            Parts(destination.LocationName, destination.Address, destination.City, destination.Title)),
            destination.ProviderPlaceId, origin, mode, current);

    private static string Parts(params string?[] values) =>
        string.Join(", ", values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value!.Trim()).Distinct());

    private static string? ExternalId(string? value)
    {
        var id = value?.Trim();
        return id is { Length: > 0 and <= 256 } && !Guid.TryParse(id, out _)
            && id.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_') ? id : null;
    }

    private static Uri Directions(string target, string? placeId, RouteOriginOption origin, string? mode, GeoPointDto? current)
    {
        var url = $"https://www.google.com/maps/dir/?api=1&destination={Encoded(target, 600)}";
        if (ExternalId(placeId) is { } destinationId)
            url += "&destination_place_id=" + Uri.EscapeDataString(destinationId);
        var originQuery = origin.Kind == "CurrentLocation"
            ? current is null ? null : Query(current.Latitude, current.Longitude, "")
            : Query(origin.Latitude, origin.Longitude, origin.Query);
        if (!string.IsNullOrWhiteSpace(originQuery)) url += "&origin=" + Encoded(originQuery, 600);
        if (ExternalId(origin.PlaceId) is { } originId && !string.IsNullOrWhiteSpace(originQuery))
            url += "&origin_place_id=" + Uri.EscapeDataString(originId);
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
