using System.Text.Json;
using TravelCompanion.Api.Models;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

internal sealed class TransferConflictException(string message) : InvalidOperationException(message);

// Only an explicit destination marks a transfer. All times are local to the trip.
internal sealed record TripTransfer(DateOnly Date, string Origin, string Destination, TimeOnly Departure, TimeOnly Arrival)
{
    public bool Allows(string city, TimeOnly time) =>
        string.Equals(city, time < Departure ? Origin : time >= Arrival ? Destination : null,
            StringComparison.OrdinalIgnoreCase);

    public static TripTransfer? ForDay(IEnumerable<Reservation> reservations, DateOnly date) =>
        reservations.FirstOrDefault(item => item.Date == date && item.TransferDestinationCity is not null)
            is { TransferDestinationCity: { } destination, EndsAt: { } arrival } item
                ? new(date, item.City, destination, item.StartsAt, arrival) : null;

    public static IReadOnlyList<BuilderTripSetupSegmentDto> ReadSegments(Trip trip) =>
        string.IsNullOrWhiteSpace(trip.BuilderSegmentsJson)
            ? [] : JsonSerializer.Deserialize<List<BuilderTripSetupSegmentDto>>(trip.BuilderSegmentsJson) ?? [];

    private static bool Matches(IReadOnlyList<string> cities, string? origin, string destination) =>
        cities.Count == 2 && string.Equals(cities[0], origin?.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(cities[1], destination.Trim(), StringComparison.OrdinalIgnoreCase);

    public static ItineraryItemMutationRequest Normalize(HttpContext context, Trip trip,
        ItineraryItemMutationRequest request, Guid? itemId = null)
    {
        if (string.IsNullOrWhiteSpace(request.TransferDestinationCity))
            return request with { TransferDestinationCity = null };

        var cities = TripCityScope.TransferRoute(ReadSegments(trip), request.Date);
        if (!Matches(cities, request.City, request.TransferDestinationCity)
            || trip.Reservations.Any(item => item.Date == request.Date && item.Id != itemId && item.TransferDestinationCity != null))
            throw new ArgumentException(ProductLanguage.Text(context,
                "Choose one transfer on a shared day, from the first city to the next.",
                "Elegí un solo traslado en el día compartido, desde la primera ciudad hacia la siguiente."));

        ArgumentException InvalidTime() => new(ProductLanguage.Text(context,
            "Enter departure and arrival times on the same day in the trip's time zone.",
            "Indicá la salida y la llegada en el mismo día y en la zona horaria del viaje."));
        if (!request.UseExactTime || request.StartsAt is not { } start
            || request.TimeZoneId is not null && request.TimeZoneId != trip.TimeZoneId
            || request.DurationMinutes is < 1 or >= 1440)
            throw InvalidTime();

        var end = request.EndsAt ?? start.AddMinutes(request.DurationMinutes ?? 0);
        var duration = (end - start).TotalMinutes;
        if (end <= start || start.Ticks % TimeSpan.TicksPerMinute != 0 || end.Ticks % TimeSpan.TicksPerMinute != 0
            || request.DurationMinutes.HasValue && request.DurationMinutes != duration)
            throw InvalidTime();

        return request with
        {
            City = cities[0], TransferDestinationCity = cities[1], EndsAt = end,
            DurationMinutes = (int)duration, TimeZoneId = trip.TimeZoneId
        };
    }

    public static void RequireCompatibleSetup(HttpContext context, Trip trip, SaveBuilderTripSetupRequest request)
    {
        if (trip.Reservations.Any(item => !BuilderSetupTransfers.IsManaged(item) && item.TransferDestinationCity is { } destination
            && (item.TimeZoneId != request.TimeZoneId
                || !Matches(TripCityScope.TransferRoute(request.Segments, item.Date), item.City, destination))))
            throw new TransferConflictException(ProductLanguage.Text(context,
                "Update or remove the affected transfer before changing the route or time zone.",
                "Modificá o quitá el traslado afectado antes de cambiar los tramos o la zona horaria."));
    }
}
