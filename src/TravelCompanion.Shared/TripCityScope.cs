using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Shared;

public static class TripCityScope
{
    public static IReadOnlyList<string> TransferRoute(IEnumerable<BuilderTripSetupSegmentDto> segments, DateOnly date)
    {
        // A→B→A on the same day is not an A→B transition even though there are two distinct cities.
        var legs = segments.Where(segment => segment.StartsOn <= date && date <= segment.EndsOn).ToArray();
        if (legs.Length != 2) return [];
        var cities = ForDate(legs, date);
        return cities.Count == 2 ? cities : [];
    }

    public static IReadOnlyList<string> ForDate(IEnumerable<BuilderTripSetupSegmentDto> segments, DateOnly date) =>
        segments.Where(segment => segment.StartsOn <= date && date <= segment.EndsOn)
            .OrderBy(segment => segment.StartsOn)
            .Select(segment => segment.City.Trim())
            .Where(city => city.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
