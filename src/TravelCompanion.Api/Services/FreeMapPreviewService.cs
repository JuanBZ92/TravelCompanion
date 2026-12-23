using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Options;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

public sealed class FreeMapPreviewService(
    TravelCompanionDbContext dbContext,
    IOptions<FreePreviewOptions> options,
    IWebHostEnvironment environment,
    IPlaceSource? placeSource = null)
{
    public async Task<IReadOnlyList<FreeMapCityDto>> GetCitiesAsync(
        CancellationToken cancellationToken = default)
    {
        var cities = await dbContext.FreeMapCities
            .AsNoTracking()
            .Where(city => city.IsEnabled)
            .OrderBy(city => city.SortOrder)
            .ThenBy(city => city.DisplayName)
            .ToListAsync(cancellationToken);
        if (cities.Count == 0) return [];
        try
        {
            var catalog = await PlaceCatalog.ReadAsync(dbContext, placeSource, cancellationToken);
            var groups = catalog.Places.Where(VisibleOnMap)
                .ToLookup(place => (place.DestinationId, Slug: ResolveCitySlug(place)));
            return cities.Select(city =>
            {
                var places = groups[(city.DestinationId, city.CitySlug)];
                return ToDto(city) with { PlaceCount = places.Count(), FreeCount = places.Count(p => p.IsFreePreview) };
            }).ToArray();
        }
        catch (PlaceSourceUnavailableException)
        {
            // Still allow opening a previously cached city without reporting a false zero.
            return cities.Select(ToDto).ToArray();
        }
    }

    private static bool VisibleOnMap(Recommendation place) =>
        place.AccessLevel == ContentAccessLevel.Free && place.Packages.Count == 0;

    public async Task<FreeMapPreviewDto?> GetCityAsync(
        string citySlug,
        CancellationToken cancellationToken = default)
    {
        var normalizedSlug = RecommendationCitySlug.FromCity(citySlug);
        var city = await dbContext.FreeMapCities
            .AsNoTracking()
            .FirstOrDefaultAsync(existing =>
                existing.IsEnabled && existing.CitySlug == normalizedSlug,
                cancellationToken);
        if (city is null)
        {
            return null;
        }

        var catalog = await PlaceCatalog.ReadAsync(dbContext, placeSource, cancellationToken);
        var recommendations = catalog.Places.Where(item => item.DestinationId == city.DestinationId && VisibleOnMap(item));

        var candidates = recommendations
            .Where(recommendation => ResolveCitySlug(recommendation) == city.CitySlug)
            .Select(recommendation => new Candidate(
                recommendation,
                CalculateDistanceKm(
                    city.CenterLatitude,
                    city.CenterLongitude,
                    recommendation.Latitude,
                    recommendation.Longitude)))
            .OrderBy(candidate => candidate.DistanceKm)
            .ThenBy(candidate => candidate.Recommendation.Title)
            .ToList();

        var markers = candidates
            .Select(candidate => candidate.Recommendation.IsFreePreview
                ? CreateUnlockedMarker(candidate)
                : CreateLockedMarker(city, candidate.Recommendation))
            .ToList();

        var unlockedCount = markers.Count(marker => marker.Access == FreeMapMarkerAccess.Unlocked);
        return new FreeMapPreviewDto(
            DateTimeOffset.UtcNow,
            ToDto(city),
            string.IsNullOrWhiteSpace(city.ContactUrl) ? null : city.ContactUrl,
            unlockedCount,
            markers.Count - unlockedCount,
            markers);
    }

    private FreeMapMarkerDto CreateLockedMarker(FreeMapCity city, Recommendation recommendation)
    {
        var key = GetObfuscationKey();
        using var hmac = new HMACSHA256(key);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{city.Id:N}:{recommendation.Id:N}"));
        var markerKey = Convert.ToHexString(hash.AsSpan(16, 10)).ToLowerInvariant();
        return new FreeMapMarkerDto(
            markerKey,
            recommendation.Latitude,
            recommendation.Longitude,
            FreeMapMarkerAccess.Locked,
            null);
    }

    private static FreeMapMarkerDto CreateUnlockedMarker(Candidate candidate)
    {
        var recommendation = candidate.Recommendation;
        return new FreeMapMarkerDto(
            recommendation.Id.ToString("N"),
            recommendation.Latitude,
            recommendation.Longitude,
            FreeMapMarkerAccess.Unlocked,
            RecommendationPresentation.ToDto(recommendation, candidate.DistanceKm) with { PackageIds = [] });
    }

    private byte[] GetObfuscationKey()
    {
        var configuredKey = options.Value.MarkerObfuscationKey;
        if (!string.IsNullOrWhiteSpace(configuredKey))
        {
            return SHA256.HashData(Encoding.UTF8.GetBytes(configuredKey));
        }

        if (environment.IsProduction())
        {
            throw new InvalidOperationException(
                "FreePreview:MarkerObfuscationKey must be configured in Production.");
        }

        return SHA256.HashData(Encoding.UTF8.GetBytes("travelcompanion-free-preview-local-only"));
    }

    private static string ResolveCitySlug(Recommendation recommendation) =>
        string.IsNullOrWhiteSpace(recommendation.CitySlug)
            ? RecommendationCitySlug.FromCity(recommendation.Neighborhood)
            : RecommendationCitySlug.FromCity(recommendation.CitySlug);

    private static FreeMapCityDto ToDto(FreeMapCity city) =>
        new(
            city.CitySlug,
            city.DisplayName,
            city.CenterLatitude,
            city.CenterLongitude,
            0m,
            city.SortOrder);

    internal static decimal CalculateDistanceKm(
        decimal originLatitude,
        decimal originLongitude,
        decimal targetLatitude,
        decimal targetLongitude)
    {
        const double earthRadiusKm = 6371;
        static double ToRadians(decimal degrees) => (double)degrees * Math.PI / 180;

        var latitudeDelta = ToRadians(targetLatitude - originLatitude);
        var longitudeDelta = ToRadians(targetLongitude - originLongitude);
        var originLatitudeRadians = ToRadians(originLatitude);
        var targetLatitudeRadians = ToRadians(targetLatitude);
        var a = Math.Sin(latitudeDelta / 2) * Math.Sin(latitudeDelta / 2)
            + Math.Cos(originLatitudeRadians) * Math.Cos(targetLatitudeRadians)
            * Math.Sin(longitudeDelta / 2) * Math.Sin(longitudeDelta / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return Math.Round((decimal)(earthRadiusKm * c), 3);
    }

    private sealed record Candidate(Recommendation Recommendation, decimal DistanceKm);
}
