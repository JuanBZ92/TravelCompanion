using System.Text.Json;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

internal static class BuilderSetupTransfers
{
    private const string Prefix = "setup-transfer-";

    internal static bool IsManaged(Reservation item) =>
        item.Owner == ItineraryItemOwner.Traveler && item.ItemSource == ItineraryItemSource.Manual
        && item.TransferDestinationCity is not null && item.ExternalId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static void Validate(HttpContext context, SaveBuilderTripSetupRequest request)
    {
        var segments = request.Segments.OrderBy(s => s.StartsOn).ToArray();
        for (int i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment is { TransportToNextCity: null, TransferDeparture: null, TransferArrival: null }) continue;
            if (segment.TransportToNextCity is not ("train" or "bus" or "flight" or "car" or "ferry" or "other")
                || i + 1 == segments.Length || segments[i + 1].StartsOn != segment.EndsOn
                || TripCityScope.TransferRoute(segments, segment.EndsOn).Count != 2)
                throw new TransferConflictException(ProductLanguage.Text(context,
                    "Choose transport between two different cities on a shared day.",
                    "Elegí un transporte entre dos ciudades distintas en el día compartido."));

            if (segment.TransferDeparture is null && segment.TransferArrival is null) continue;
            if (segment.TransferDeparture is not TimeOnly start || segment.TransferArrival is not TimeOnly end
                || start >= end || start.Ticks % TimeSpan.TicksPerMinute != 0 || end.Ticks % TimeSpan.TicksPerMinute != 0)
                throw new TransferConflictException(ProductLanguage.Text(context,
                    "Enter departure and arrival times on the same day.",
                    "Indicá la salida y la llegada del traslado en el mismo día."));
        }
    }

    // The setup editor only manages its own timed transfers. Reuse an existing
    // activity ID when its date changes to keep linked notes and expenses intact.
    internal static void Synchronize(HttpContext context, TravelCompanionDbContext db, Trip trip)
    {
        var previous = trip.Reservations.Where(IsManaged).ToList();
        trip.Reservations.RemoveAll(IsManaged);
        var segments = TripTransfer.ReadSegments(trip);
        for (int i = 0; i + 1 < segments.Count; i++)
        {
            var leg = segments[i];
            if (leg.TransferDeparture is not TimeOnly start || leg.TransferArrival is not TimeOnly end) continue;
            var city = leg.City.Trim();
            var destination = segments[i + 1].City.Trim();
            var date = leg.EndsOn;
            if (trip.Reservations.Any(r => r.Date == date && (r.TransferDestinationCity is not null ||
                r.StartsAt == start && (!BuilderSetupStays.IsManaged(r) || r.TimePrecision == ItineraryTimePrecision.Exact))))
                throw new TransferConflictException(ProductLanguage.Text(context,
                    "A transfer or another plan already occupies this time. Check your itinerary.",
                    "Ya hay un traslado u otro plan en ese horario. Revisá tu itinerario."));

            var period = TripPlanPeriods.Resolve(start);
            var block = trip.DayPlans.Single(day => day.Date == date).Blocks.Single(b => b.PeriodKey == period.Key);
            var title = $"{Transport(context, leg.TransportToNextCity)} · {city} → {destination}";
            if (title.Length > 160) title = Transport(context, leg.TransportToNextCity);
            var item = previous.Where(r => r.City.Equals(city, StringComparison.OrdinalIgnoreCase)
                    && destination.Equals(r.TransferDestinationCity, StringComparison.OrdinalIgnoreCase))
                .OrderBy(r => Math.Abs(r.Date.DayNumber - date.DayNumber)).FirstOrDefault();
            bool create = item is null;
            if (item is not null) previous.Remove(item);
            else item = new Reservation
            {
                Id = Guid.NewGuid(), TripId = trip.Id, ExternalId = Prefix + Guid.NewGuid().ToString("N"),
                Owner = ItineraryItemOwner.Traveler, ItemSource = ItineraryItemSource.Manual,
                Flexibility = ItineraryFlexibility.FixedByTraveler, TimePrecision = ItineraryTimePrecision.Exact,
                ReminderEnabled = false, Title = title, LocationName = city, City = city,
                Address = "", ConfirmationCode = "", Notes = ""
            };
            item.Title = title;
            item.City = item.LocationName = city;
            item.TransferDestinationCity = destination;
            item.Date = date;
            item.StartsAt = start;
            item.EndsAt = end;
            item.DurationMinutes = (int)(end - start).TotalMinutes;
            item.TimeZoneId = trip.TimeZoneId;
            item.TripDayBlock = block;
            item.TripDayBlockId = block.Id;
            item.SortOrder = trip.Reservations.Where(r => r.TripDayBlockId == block.Id)
                .Select(r => r.SortOrder).DefaultIfEmpty().Max() + 1;
            trip.Reservations.Add(item);
            if (create) db.Reservations.Add(item);
        }
        db.Reservations.RemoveRange(previous);
    }

    // Direct itinerary edits take ownership. A later setup save must neither
    // recreate a deleted activity nor overwrite a manually edited one.
    internal static void Detach(Trip trip, Reservation item)
    {
        if (!IsManaged(item)) return;
        item.ExternalId = null;
        trip.BuilderSegmentsJson = JsonSerializer.Serialize(TripTransfer.ReadSegments(trip).Select(s =>
            s.EndsOn == item.Date && s.City.Trim().Equals(item.City, StringComparison.OrdinalIgnoreCase)
                ? s with { TransportToNextCity = null, TransferDeparture = null, TransferArrival = null } : s));
    }

    private static string Transport(HttpContext context, string? code) => code switch
    {
        "train" => ProductLanguage.Text(context, "Train", "Tren"),
        "bus" => ProductLanguage.Text(context, "Bus", "Autobús"),
        "flight" => ProductLanguage.Text(context, "Flight", "Vuelo"),
        "car" => ProductLanguage.Text(context, "Car", "Auto"),
        "ferry" => ProductLanguage.Text(context, "Ferry", "Ferri"),
        _ => ProductLanguage.Text(context, "Transfer", "Traslado")
    };
}
