using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Controllers;

[ApiController]
[Route("api/mobile/itinerary/{id:guid}/route")]
[EnableRateLimiting("ItineraryRoutes")]
public sealed class ItineraryRoutesController(TravelCompanionDbContext db, TravelerAccessService accessService,
    IGoogleRoutesService routes, UserSessionService sessions) : ControllerBase
{
    [HttpPost]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<ItineraryRouteDto>> Estimate(Guid id, ItineraryRouteRequest request, CancellationToken ct)
    {
        var access = await accessService.GetAsync(HttpContext, ct);
        if (access is null) return Unauthorized();
        if (!access.Capabilities.CanCalculateRoutes || access.TripId is null) return Forbid();
        if (request.Mode is not ("DRIVE" or "TRANSIT" or "WALK") ||
            request.IncludeGeometry && (!request.ExpectedTripId.HasValue || !request.ExpectedRevision.HasValue) ||
            request.ExpectedRevision is < 0 || request.ExpectedTripId == Guid.Empty ||
            request.Latitude is < -90 or > 90 || request.Longitude is < -180 or > 180 ||
            request.Latitude.HasValue != request.Longitude.HasValue || request.ArrivalMarginMinutes is < 0 or > 120 ||
            request.OriginKind is not (null or "CurrentLocation" or "Hotel" or "PreviousActivity") ||
            request.OriginKind == "CurrentLocation" && !request.Latitude.HasValue ||
            (request.OriginKind is "Hotel" or "PreviousActivity") && request.Latitude.HasValue ||
            (request.OriginKind == "PreviousActivity") != request.PreviousActivityId.HasValue) return BadRequest();
        if (request.ExpectedTripId.HasValue && request.ExpectedTripId != access.TripId) return Conflict();
        var item = await db.Reservations.AsNoTracking().Include(r => r.Trip)
            .SingleOrDefaultAsync(r => r.Id == id && r.TripId == access.TripId && r.Trip!.AppUserId == access.User.Id
                && !r.Trip.IsArchived && r.Trip.PublicationStatus == TripPublicationStatus.Published, ct);
        if (item is null) return NotFound();
        var trip = item.Trip!;
        if (request.ExpectedRevision.HasValue && request.ExpectedRevision != trip.PlanRevision) return Conflict();
        var destinationItem = TravelerItineraryService.ToDto(item);
        var timed = ItineraryRoutePolicy.TryBounds(destinationItem, trip.TimeZoneId, out var start, out _);
        if (!timed && (!request.IncludeGeometry || destinationItem.TimePrecision != ItineraryTimePrecision.PeriodOnly))
            return BadRequest();
        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(item.TimeZoneId ?? trip.TimeZoneId); }
        catch (TimeZoneNotFoundException) { return Ok(new ItineraryRouteDto(request.Mode, "Unavailable", "")); }
        catch (InvalidTimeZoneException) { return Ok(new ItineraryRouteDto(request.Mode, "Unavailable", "")); }
        var now = DateTimeOffset.UtcNow;
        if (timed ? start <= now : item.Date < DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).Date))
            return Ok(new ItineraryRouteDto(request.Mode, "Past", ""));
        DateTimeOffset? target = timed ? start.AddMinutes(-request.ArrivalMarginMinutes) : null;
        if (request.Mode == "TRANSIT" && target > now.AddDays(100)) return Ok(new ItineraryRouteDto(request.Mode, "TooEarly", ""));
        var destination = new RouteWaypoint(destinationItem.ProviderPlaceId, destinationItem.Latitude, destinationItem.Longitude);
        RouteWaypoint? origin = null;
        DateTimeOffset? previousEnd = null;
        var label = "Hotel/base";
        var originKind = "Hotel";
        if (request.Latitude.HasValue && request.Longitude.HasValue)
        {
            origin = new(null, request.Latitude, request.Longitude);
            label = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en"
                ? "Your location" : "Tu ubicación";
            originKind = "CurrentLocation";
        }
        else if (request.OriginKind == "PreviousActivity")
        {
            // Restrict candidates to the authenticated trip before resolving the previous commitment.
            var candidates = db.Reservations.AsNoTracking()
                .Where(r => r.TripId == item.TripId && r.Id != id);
            // The map follows day order. The timed planner's 24 h UTC window
            // can span -3/+2 calendar dates with offsets -12 through +14.
            var rows = request.IncludeGeometry
                ? await candidates.Where(r => r.Date == item.Date || r.Date < item.Date && r.EndsOn >= item.Date).ToListAsync(ct)
                : await candidates.Where(r => r.Date >= item.Date.AddDays(-3) && r.Date <= item.Date.AddDays(2)).ToListAsync(ct);
            var items = rows.Select(TravelerItineraryService.ToDto);
            var previous = request.IncludeGeometry
                ? ItineraryRoutePolicy.PreviousForMap(items, destinationItem)
                : ItineraryRoutePolicy.Previous(items, destinationItem, trip.TimeZoneId);
            if (previous is null || previous.Id != request.PreviousActivityId) return BadRequest();
            origin = new(previous.ProviderPlaceId, previous.Latitude, previous.Longitude);
            label = previous.Title;
            originKind = "PreviousActivity";
            if (ItineraryRoutePolicy.TryBounds(previous, trip.TimeZoneId, out _, out var end))
                previousEnd = end;
        }
        else
        {
            var day = await db.TripDayPlans.AsNoTracking().SingleOrDefaultAsync(d => d.TripId == item.TripId && d.Date == item.Date, ct);
            if (day is not null)
            {
                origin = new(day.BaseProviderPlaceId, day.BaseLatitude, day.BaseLongitude);
                label = string.IsNullOrWhiteSpace(day.HotelBase) ? label : day.HotelBase;
            }
            if (origin is null || !origin.IsValid)
            {
                var stay = await db.Reservations.AsNoTracking()
                    .Where(r => r.TripId == item.TripId && r.Type == ReservationType.Lodging && r.Date <= item.Date
                        && (r.EndsOn == null ? r.Date == item.Date : r.EndsOn >= item.Date))
                    .OrderByDescending(r => r.Date).ThenBy(r => r.Id).FirstOrDefaultAsync(ct);
                if (stay is not null)
                {
                    origin = new(stay.ProviderPlaceId, stay.Latitude, stay.Longitude);
                    label = string.IsNullOrWhiteSpace(stay.LocationName) ? stay.Title : stay.LocationName;
                }
            }
        }
        if (origin is null || !origin.IsValid || !destination.IsValid)
            return Ok(new ItineraryRouteDto(request.Mode, "NoLocation", label, OriginKind: originKind));
        var estimate = request.IncludeGeometry
            ? await routes.EstimateWithGeometryAsync(origin, destination, request.Mode, target, ct)
            : await routes.EstimateAsync(origin, destination, request.Mode, target!.Value, ct);
        // The provider may have been in flight while the pass or itinerary changed.
        sessions.InvalidateRequestCache(HttpContext);
        var current = await accessService.GetAsync(HttpContext, ct);
        if (current is null || current.Session.SessionId != access.Session.SessionId || current.User.Id != access.User.Id)
            return Unauthorized();
        if (!current.Capabilities.CanCalculateRoutes) return Forbid();
        if (current.TripId != trip.Id || !await db.Trips.AsNoTracking().AnyAsync(t => t.Id == trip.Id
            && t.AppUserId == current.User.Id && !t.IsArchived && t.PublicationStatus == TripPublicationStatus.Published
            && t.PlanRevision == trip.PlanRevision, ct)) return Conflict();
        if (estimate is null || estimate.Minutes <= 0 || timed && estimate.LeaveAt is null
            || request.IncludeGeometry && estimate.Geometry is not { Count: >= 2 })
            return Ok(new ItineraryRouteDto(request.Mode, "Unavailable", label, OriginKind: originKind));
        DateTimeOffset? leave = timed ? TimeZoneInfo.ConvertTime(estimate.LeaveAt!.Value, zone) : null;
        var departureLabel = leave is { } departure
            ? departure.ToString(DateOnly.FromDateTime(departure.Date) == item.Date ? "HH:mm" : "dd/MM HH:mm")
            : null;
        return Ok(new ItineraryRouteDto(request.Mode, "Available", label, estimate.Minutes, leave,
            leave <= now, departureLabel, originKind)
        {
            ArrivalMarginMinutes = timed ? request.ArrivalMarginMinutes : 0,
            PreviousActivityOverlapsDeparture = previousEnd > leave,
            Geometry = request.IncludeGeometry ? estimate.Geometry : null
        });
    }
}
