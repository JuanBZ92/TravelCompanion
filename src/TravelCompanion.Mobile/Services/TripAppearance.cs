using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

internal enum TripAppearanceMode { Automatic, Day, Night }

internal readonly record struct TripAppearancePlan(bool IsNight, DateTimeOffset? NextChange);

internal static class TripAppearance
{
    private const string PreferenceKey = "app_appearance";
    private const string Japan = "Asia/Tokyo";
    private const double Radians = Math.PI / 180;
    private static readonly (double Latitude, double Longitude) Tokyo = (35.681236, 139.767125);

    internal static event EventHandler? ModeChanged;

    // This is a device preference, independent of the current account and trip.
    internal static TripAppearanceMode Mode
    {
        get => Preferences.Default.Get(PreferenceKey, string.Empty) switch
        {
            nameof(TripAppearanceMode.Day) => TripAppearanceMode.Day,
            nameof(TripAppearanceMode.Night) => TripAppearanceMode.Night,
            _ => TripAppearanceMode.Automatic
        };
        set
        {
            if (value == Mode) return;
            Preferences.Default.Set(PreferenceKey, value.ToString());
            ModeChanged?.Invoke(null, EventArgs.Empty);
        }
    }

    internal static DateOnly Today(DateTimeOffset now) =>
        DateOnly.FromDateTime(UpcomingActivitySelector.GetTripNow(Japan, now));

    internal static BuilderTripSetupSegmentDto? DayBase(BuilderTripSetupDto? setup, DateOnly date) =>
        setup is { IsConfigured: true, ArrivalDate: { } start, DepartureDate: { } end }
            && date >= start && date <= end ? TripDayOverview.DayBases(setup).GetValueOrDefault(date) : null;

    internal static TripAppearancePlan Resolve(TripAppearanceMode mode, DateTimeOffset now,
        BuilderTripSetupSegmentDto? segment)
    {
        if (mode != TripAppearanceMode.Automatic) return new(mode == TripAppearanceMode.Night, null);
        var local = UpcomingActivitySelector.GetTripNow(Japan, now);
        var date = DateOnly.FromDateTime(local);
        var midnight = new DateTimeOffset(local.Date, local - now.UtcDateTime);
        var (latitude, longitude) = Coordinates(date, segment);
        var (sunrise, sunset) = SunTimes(midnight, latitude, longitude);
        if (now < sunrise) return new(true, sunrise);
        if (now < sunset) return new(false, sunset);
        // The base for tomorrow can be in a different city.
        return new(true, midnight.AddDays(1));
    }

    private static (double, double) Coordinates(DateOnly date, BuilderTripSetupSegmentDto? segment)
    {
        if (segment is null || date < segment.StartsOn || date > segment.EndsOn) return Tokyo;
        // A missing or zero-filled hotel point must not shift the clock away from the city.
        if (segment.HotelLatitude is decimal lat and >= 20 and <= 46
            && segment.HotelLongitude is decimal lng and >= 122 and <= 154)
            return ((double)lat, (double)lng);
        return KnownCityCenter(segment.City) ?? Tokyo;
    }

    // The daylight calculation can default to Tokyo. A map must never invent its center.
    internal static (double Latitude, double Longitude)? KnownCityCenter(string? city) =>
        city?.Trim().ToLowerInvariant() switch
        {
            "tokyo" or "tokio" or "tōkyō" or "東京" => Tokyo,
            "kyoto" or "kioto" or "kyōto" or "京都" => (35.0037, 135.7688),
            "osaka" or "ōsaka" or "大阪" => (34.6937, 135.5023),
            _ => null
        };

    // NOAA, General Solar Position Calculations (solar noon, zenith 90.833°).
    // https://gml.noaa.gov/grad/solcalc/solareqns.PDF
    private static (DateTimeOffset Sunrise, DateTimeOffset Sunset) SunTimes(
        DateTimeOffset midnight, double latitude, double longitude)
    {
        var days = DateTime.IsLeapYear(midnight.Year) ? 366 : 365;
        var year = 2 * Math.PI * (midnight.DayOfYear - 1) / days;
        var (sin, cos) = Math.SinCos(year);
        var (sin2, cos2) = Math.SinCos(2 * year);
        var (sin3, cos3) = Math.SinCos(3 * year);
        var equation = 229.18 * (0.000075 + 0.001868 * cos - 0.032077 * sin
            - 0.014615 * cos2 - 0.040849 * sin2);
        var declination = 0.006918 - 0.399912 * cos + 0.070257 * sin
            - 0.006758 * cos2 + 0.000907 * sin2 - 0.002697 * cos3 + 0.00148 * sin3;
        var lat = latitude * Radians;
        var halfDay = 4 * Math.Acos(Math.Cos(90.833 * Radians) / (Math.Cos(lat) * Math.Cos(declination))
            - Math.Tan(lat) * Math.Tan(declination)) / Radians;
        var noon = 720 - 4 * longitude - equation + midnight.Offset.TotalMinutes;
        return (midnight.AddMinutes(Math.Round(noon - halfDay)), midnight.AddMinutes(Math.Round(noon + halfDay)));
    }
}

// All calls start on the UI thread. A switch of window, trip or preference supersedes a pending disk read.
internal sealed class TripAppearanceCycle(TimeProvider clock, Func<DateOnly, Task<BuilderTripSetupSegmentDto?>> loadBase)
{
    private long revision;

    internal void Invalidate() => revision++;

    internal async Task<TripAppearancePlan?> RefreshAsync()
    {
        var request = ++revision;
        var mode = TripAppearance.Mode;
        var instant = clock.GetUtcNow();
        if (mode != TripAppearanceMode.Automatic) return TripAppearance.Resolve(mode, instant, null);
        var date = TripAppearance.Today(instant);
        var segment = await loadBase(date);
        if (request != revision || TripAppearance.Mode != mode) return null;
        instant = clock.GetUtcNow();
        if (TripAppearance.Today(instant) != date) return await RefreshAsync();
        return TripAppearance.Resolve(mode, instant, segment);
    }
}
