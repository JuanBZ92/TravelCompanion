using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

internal static class BuilderSetupStays
{
    private const string Prefix = "setup-stay-";

    internal static bool IsManaged(Reservation item) =>
        item is { Owner: ItineraryItemOwner.Traveler, Type: ReservationType.Lodging, ItemSource: ItineraryItemSource.Manual }
        && item.ExternalId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    // The arriving segment owns a shared transfer night. A departure-day base never adds a night.
    private static IEnumerable<(BuilderTripSetupSegmentDto Hotel, DateOnly Checkout)> Stays(
        IReadOnlyList<BuilderTripSetupSegmentDto> segments)
    {
        var sorted = segments.OrderBy(s => s.StartsOn).ToArray();
        BuilderTripSetupSegmentDto? current = null;
        for (var i = 0; i < sorted.Length; i++)
        {
            var next = sorted[i];
            var checkout = i + 1 < sorted.Length ? sorted[i + 1].StartsOn : next.EndsOn;
            if (checkout <= next.StartsOn) continue;
            if (current is not null && (!SameHotel(current, next) || string.IsNullOrWhiteSpace(next.HotelName)))
            {
                yield return (current, next.StartsOn);
                current = null;
            }
            if (!string.IsNullOrWhiteSpace(next.HotelName)) current ??= next;
        }
        if (current is not null) yield return (current, sorted[^1].EndsOn);
    }

    private static bool SameHotel(BuilderTripSetupSegmentDto a, BuilderTripSetupSegmentDto b) =>
        string.Equals(a.City.Trim(), b.City.Trim(), StringComparison.OrdinalIgnoreCase)
        && (string.IsNullOrWhiteSpace(a.HotelPlaceId) && string.IsNullOrWhiteSpace(b.HotelPlaceId)
            ? string.Equals(a.HotelName?.Trim(), b.HotelName?.Trim(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(a.HotelAddress?.Trim() ?? "", b.HotelAddress?.Trim() ?? "", StringComparison.OrdinalIgnoreCase)
            : a.HotelPlaceId?.Trim() == b.HotelPlaceId?.Trim());

    internal static void Synchronize(TravelCompanionDbContext db, Trip trip, IReadOnlyList<BuilderTripSetupSegmentDto> segments)
    {
        var previous = trip.Reservations.Where(IsManaged).ToList();
        foreach (var (hotel, checkout) in Stays(segments))
        {
            var name = hotel.HotelName!.Trim();
            var place = hotel.HotelPlaceId?.Trim();
            var city = hotel.City.Trim();
            // Preserve references to this stay when its dates move. Never repurpose another booking.
            var item = previous.Where(r => r.City.Equals(city, StringComparison.OrdinalIgnoreCase)
                    && (!string.IsNullOrEmpty(place) ? r.ProviderPlaceId == place :
                        string.IsNullOrEmpty(r.ProviderPlaceId) && r.Title == ShortName(name)))
                .OrderBy(r => Math.Abs(r.Date.DayNumber - hotel.StartsOn.DayNumber)).FirstOrDefault();
            if (item is not null) previous.Remove(item);
            else
            {
                item = new Reservation
                {
                    Id = Guid.NewGuid(), TripId = trip.Id, ExternalId = Prefix + Guid.NewGuid().ToString("N"),
                    Type = ReservationType.Lodging, Owner = ItineraryItemOwner.Traveler, ItemSource = ItineraryItemSource.Manual,
                    PlanningKind = ScheduleItemKind.TravelerReservation, Flexibility = ItineraryFlexibility.ConfirmedReservation,
                    Title = ShortName(name), LocationName = ShortName(name), City = city, Address = "", ConfirmationCode = "", Notes = ""
                };
                trip.Reservations.Add(item);
                db.Reservations.Add(item);
            }
            item.Title = item.LocationName = ShortName(name);
            item.City = city;
            item.Date = hotel.StartsOn;
            item.EndsOn = checkout;
            item.TimeZoneId = trip.TimeZoneId;
            item.StartsAt = hotel.HotelCheckIn ?? new TimeOnly(15, 0);
            item.TimePrecision = hotel.HotelCheckIn.HasValue ? ItineraryTimePrecision.Exact : ItineraryTimePrecision.PeriodOnly;
            item.Address = hotel.HotelAddress?.Trim() ?? "";
            item.ProviderPlaceId = place;
            item.Latitude = hotel.HotelLatitude;
            item.Longitude = hotel.HotelLongitude;
        }
        foreach (var removed in previous) trip.Reservations.Remove(removed);
        db.Reservations.RemoveRange(previous);
    }

    // Hotel bases allow 180 characters, reservation titles and locations allow 160.
    private static string ShortName(string name) =>
        name.Length <= 160 ? name : name[..(char.IsHighSurrogate(name[159]) ? 159 : 160)];
}
