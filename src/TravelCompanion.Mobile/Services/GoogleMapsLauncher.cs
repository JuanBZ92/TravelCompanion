using System.Globalization;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public static class GoogleMapsLauncher
{
    internal static Task<bool> OpenDirectionsAsync(Uri directions) => Launcher.Default.TryOpenAsync(directions);

    public static Task<bool> OpenDirectionsAsync(RecommendationDto recommendation)
    {
        var target = recommendation.Latitude is >= -90 and <= 90 && recommendation.Longitude is >= -180 and <= 180
            && (recommendation.Latitude != 0 || recommendation.Longitude != 0)
            ? string.Create(CultureInfo.InvariantCulture, $"{recommendation.Latitude},{recommendation.Longitude}")
            : $"{recommendation.Title}, {recommendation.Neighborhood}";
        var url = $"https://www.google.com/maps/dir/?api=1&destination={Uri.EscapeDataString(target)}";
        if (!string.IsNullOrWhiteSpace(recommendation.ProviderPlaceId))
            url += $"&destination_place_id={Uri.EscapeDataString(recommendation.ProviderPlaceId.Trim())}";
        return Launcher.Default.TryOpenAsync(new Uri(url));
    }

    public static Task<bool> OpenAsync(RecommendationDto recommendation)
    {
        var queryParts = new[] { recommendation.Title, recommendation.Neighborhood }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim());
        var query = string.Join(", ", queryParts);

        if (string.IsNullOrWhiteSpace(query))
        {
            return OpenAsync(recommendation.Latitude, recommendation.Longitude);
        }

        return OpenAsync(query, recommendation.ProviderPlaceId);
    }

    public static Task<bool> OpenAsync(decimal latitude, decimal longitude)
    {
        var coordinates = string.Create(
            CultureInfo.InvariantCulture,
            $"{latitude},{longitude}");

        return OpenAsync(coordinates);
    }

    public static Task<bool> OpenAsync(string query, string? providerPlaceId = null)
    {
        var url = $"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString(query)}";
        if (!string.IsNullOrWhiteSpace(providerPlaceId))
        {
            url += $"&query_place_id={Uri.EscapeDataString(providerPlaceId.Trim())}";
        }

        return Launcher.Default.TryOpenAsync(new Uri(url));
    }
}
