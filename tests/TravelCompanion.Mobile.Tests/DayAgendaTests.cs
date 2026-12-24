using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

public class DayAgendaTests
{
    private static readonly DateOnly Date = new(2026, 9, 8);
    private static DateTimeOffset At(int hour) => new(2026, 9, 8, hour, 0, 0, TimeSpan.FromHours(9));
    private static ScheduleItemDto Plan(int start, int end) => new(Guid.NewGuid(), null, ReservationType.Event,
        Date, new(start, 0), Date, new(end, 0), "Nijo", "Kyoto", "Nijo", "Kyoto", "", "",
        null, null, null, null, null, null, Latitude: 35, Longitude: 135);
    private static TripScheduleDto Trip(params ScheduleItemDto[] items) =>
        new(Guid.NewGuid(), "QA", "Japan", Date, Date.AddDays(6), items);

    [Fact]
    public void One_order_preserves_duplicate_visits_and_numbers_missing_coordinates()
    {
        var early = Plan(8, 9);
        var lunch = Plan(12, 13) with { Latitude = null, Longitude = null };
        var late = Plan(15, 17);
        var rows = DayAgenda.Build(Trip(late, early, lunch, early), Date, At(10));
        var stops = rows.Select(r => r.Stop).OfType<DayStop>().ToArray();
        Assert.Equal([early.Id, lunch.Id, late.Id], stops.Select(s => s.Item.Id));
        Assert.True(stops[0].IsPast);
        Assert.Equal(lunch.Id, Assert.Single(stops, s => s.IsNext).Item.Id);
        Assert.Equal([1, 3], Assert.Single(DayMapMarker.For(stops)).Visits.Select(s => s.Number));
        Assert.Equal(late.Id, DayMapMarker.Selected(stops, late.Id)?.Item.Id);
        Assert.Equal(lunch.Id, DayMapMarker.Selected(stops, Guid.NewGuid())?.Item.Id);
    }

    [Fact]
    public void Only_user_facing_confirmation_codes_appear_on_the_timeline()
    {
        var visit = Plan(10, 11) with { ConfirmationCode = " AI-plan " };
        var booking = Plan(14, 15) with { ConfirmationCode = "QA-R21" };
        var rows = DayAgenda.Build(Trip(visit, booking), Date, At(7));
        Assert.Equal(booking.Id, Assert.Single(rows, r => r.HasConfirmation).Item!.Id);
    }

    [Fact]
    public void Personal_booking_with_no_code_still_has_a_ticket_label()
    {
        var booking = Plan(14, 15) with { PlanningKind = ScheduleItemKind.TravelerReservation,
            Owner = ItineraryItemOwner.Traveler, Flexibility = ItineraryFlexibility.ConfirmedReservation };
        var rows = DayAgenda.Build(Trip(Plan(9, 10), booking), Date, At(7));
        var ticket = Assert.Single(rows, row => row.HasConfirmation);
        Assert.Equal(booking.Id, ticket.Item!.Id);
        Assert.Equal(TravelCompanion.Mobile.Services.LocalizationResourceManager.Instance["BookingConfirmed"], ticket.Confirmation);
    }

    [Fact]
    public void Gaps_trim_crossing_and_nested_reservations_then_skip_short_intervals()
    {
        var trip = Trip(Plan(11, 13), Plan(12, 14), Plan(14, 16) with { StartsAt = new(14, 30) }, Plan(18, 19));
        var gaps = DayAgenda.Gaps(trip, Date, At(10)).ToArray();
        Assert.Equal(["10:00 – 11:00", "16:00 – 18:00", "19:00 – 20:00", "20:00 – 23:00"], gaps.Select(g => g.Range));
        Assert.Equal(["16:00 – 18:00", "20:00 – 23:00"], DayAgenda.Gaps(trip, Date, At(10), 90).Select(g => g.Range));
    }

    [Fact]
    public void Check_in_does_not_consume_the_entire_stay_and_flexible_period_has_no_fake_time()
    {
        var stay = Plan(15, 11) with { Type = ReservationType.Lodging, EndsOn = Date.AddDays(5) };
        var idea = Plan(12, 13) with { TimePrecision = ItineraryTimePrecision.PeriodOnly };
        var gaps = DayAgenda.Gaps(Trip(stay, idea), Date, At(10)).ToArray();
        Assert.DoesNotContain(gaps, g => g.Period == "midday");
        Assert.Contains(gaps, g => g.Start.Hour == 16);
        Assert.Empty(DayAgenda.Build(Trip(stay), Date.AddDays(-1), At(10)));
        Assert.Empty(DayAgenda.Gaps(Trip(stay), Date, At(10).AddDays(1)));
    }

    [Fact]
    public void Overnight_flight_keeps_first_number_and_blocks_the_arrival_morning()
    {
        var flight = Plan(23, 10) with { Type = ReservationType.Flight, Date = Date.AddDays(-1) };
        var rows = DayAgenda.Build(Trip(Plan(12, 13), flight), Date, At(8));
        Assert.Equal(flight.Id, rows.First().Item?.Id);
        Assert.True(rows.First().IsNext);
        Assert.Equal(10, rows.First(r => r.IsGap).Gap!.Start.Hour);
    }

    [Fact]
    public void It_is_unsafe_to_offer_gaps_when_a_time_zone_cannot_be_resolved()
    {
        Assert.Empty(DayAgenda.Gaps(Trip(Plan(11, 13) with { TimeZoneId = "Invalid/Zone" }), Date, At(7)));
    }
}
