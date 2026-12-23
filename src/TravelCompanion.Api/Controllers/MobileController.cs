using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Controllers;

[ApiController]
[Route("api/mobile")]
public sealed class MobileController(
    TravelCompanionDbContext dbContext,
    UserSessionService sessionService,
    TravelerAccessService accessService,
    FreeTrialAccessService freeTrialAccessService,
    ITodayRecommendationService todayRecommendationService,
    ILogger<MobileController> logger,
    IPlaceSource? placeSource = null) : ControllerBase
{
    [HttpGet("sync-state")]
    public async Task<ActionResult<MobileSyncStateDto>> GetSyncState(CancellationToken cancellationToken = default)
    {
        var access = await accessService.GetAsync(HttpContext, cancellationToken);
        if (access is null)
        {
            return Unauthorized();
        }

        var trialAccess = access.TrialAccess;
        var visibleTripId = VisibleTripId(access);
        var trip = visibleTripId.HasValue
            ? await dbContext.Trips.AsNoTracking()
                .Where(item => item.Id == visibleTripId.Value && item.AppUserId == access.User.Id && !item.IsArchived)
                .Select(item => new { item.Id, item.DestinationId, item.PlanRevision, DestinationSlug = item.Destination!.Slug })
                .SingleOrDefaultAsync(cancellationToken)
            : null;

        var destination = trip is not null
            ? new { Id = trip.DestinationId, Slug = trip.DestinationSlug }
            : await dbContext.BuilderAccessGrants.AsNoTracking()
                .Where(grant => grant.AppUserId == access.User.Id && grant.TripId == access.TripId
                    && grant.Status == BuilderAccessStatus.Active
                    && grant.RevokedAtUtc == null
                    && (!grant.ExpiresAtUtc.HasValue || grant.ExpiresAtUtc > DateTimeOffset.UtcNow))
                .OrderByDescending(grant => grant.CreatedAtUtc)
                .Select(grant => new { Id = grant.DestinationId, Slug = grant.Destination!.Slug })
                .FirstOrDefaultAsync(cancellationToken);

        if (destination is null && access.ExperienceMode == ExperienceMode.FreePreview)
        {
            destination = await dbContext.FreeMapCities.AsNoTracking()
                .Where(city => city.IsEnabled)
                .OrderBy(city => city.SortOrder)
                .Select(city => new { Id = city.DestinationId, Slug = city.Destination!.Slug })
                .FirstOrDefaultAsync(cancellationToken);
        }

        var scopes = new List<string> { MobileDataVersionScopes.Today(access.User.Id), MobileDataVersionScopes.PlacePhotos };
        if (access.ExperienceMode == ExperienceMode.FreePreview)
        {
            scopes.Add(MobileDataVersionScopes.FreeCatalogGlobal);
        }
        if (destination is not null)
        {
            scopes.Add(MobileDataVersionScopes.Catalog(destination.Id));
            scopes.Add(MobileDataVersionScopes.FreeCatalog(destination.Id));
        }
        if (trip is not null)
        {
            scopes.Add(MobileDataVersionScopes.Documents(trip.Id));
        }

        var versions = await dbContext.MobileDataVersions.AsNoTracking()
            .Where(version => scopes.Contains(version.Scope))
            .ToDictionaryAsync(version => version.Scope, version => version.Version, cancellationToken);
        long Version(string scope) => versions.GetValueOrDefault(scope, 1);

        var catalogAvailable = true;
        var remoteVersion = 0L;
        if (placeSource is not null && destination?.Slug == "japon")
        {
            try { remoteVersion = (await placeSource.ReadAsync(cancellationToken)).Version; }
            catch (PlaceSourceUnavailableException)
            {
                // Return current access, trip and document versions even if places cannot refresh.
                // A failed catalog request must never be treated as an empty catalog.
                catalogAvailable = false;
            }
        }
        var features = await dbContext.MobileFeatureSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var state = new MobileSyncStateDto(
            access.Capabilities,
            access.Session.ExpiresAt,
            trip?.Id,
            destination?.Id,
            destination?.Slug,
            destination is null ? 1 : Version(MobileDataVersionScopes.Catalog(destination.Id)) ^ remoteVersion,
            trip?.PlanRevision ?? 0,
            trip is null ? 1 : Version(MobileDataVersionScopes.Documents(trip.Id)),
            Version(MobileDataVersionScopes.Today(access.User.Id)),
            remoteVersion ^ (access.ExperienceMode == ExperienceMode.FreePreview
                ? Version(MobileDataVersionScopes.FreeCatalogGlobal)
                : destination is null ? 1 : Version(MobileDataVersionScopes.FreeCatalog(destination.Id))),
            TrialAccess: trialAccess,
            AccessMode: access.Session.AccessMode,
            CatalogAvailable: catalogAvailable,
            Features: features?.ToDto() ?? new(),
            PlacePhotoVersion: versions.GetValueOrDefault(MobileDataVersionScopes.PlacePhotos));
        var etag = CreateSyncETag(access.User.Id, state);
        Response.Headers.ETag = etag;
        if (Request.Headers.IfNoneMatch.Any(value => string.Equals(value, etag, StringComparison.Ordinal)))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        return Ok(state);
    }

    internal static string CreateSyncETag(Guid userId, MobileSyncStateDto state)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { userId, state });
        return $"\"m3-{Convert.ToHexString(SHA256.HashData(payload))}\"";
    }

    [HttpGet("discover")]
    public async Task<ActionResult<MobileDiscoverDto>> GetDiscover(
        [FromQuery] string? destinationSlug = null,
        CancellationToken cancellationToken = default)
    {
        using var operation = DatabaseOperation.Begin("discover", logger);
        var totalStopwatch = Stopwatch.StartNew();

        var userStopwatch = Stopwatch.StartNew();
        var user = await sessionService.GetUserAsync(HttpContext, cancellationToken);
        userStopwatch.Stop();
        if (user is null)
        {
            return Unauthorized();
        }

        var sessionTripId = await sessionService.GetSessionTripIdAsync(HttpContext, cancellationToken);
        var destinationStopwatch = Stopwatch.StartNew();
        var destination = string.IsNullOrWhiteSpace(destinationSlug) && sessionTripId.HasValue
            ? await FindDestinationForTripAsync(user.Id, sessionTripId.Value, cancellationToken)
            : await FindDestinationAsync(destinationSlug, cancellationToken);
        destinationStopwatch.Stop();
        if (destination is null)
        {
            return NotFound();
        }

        var entitlements = ToEntitlementsDto(user);
        var recommendationsStopwatch = Stopwatch.StartNew();
        var isFreePreview = RecommendationAccessQuery.IsRestrictedCatalog(await sessionService.GetSessionAccessModeAsync(HttpContext, cancellationToken));
        var recommendations = await GetUnlockedRecommendationsAsync(destination.Id, entitlements, isFreePreview, cancellationToken);
        recommendationsStopwatch.Stop();
        operation.Rows = recommendations.Count;
        totalStopwatch.Stop();

        Response.Headers["Server-Timing"] = FormatServerTiming(
            ("session", userStopwatch.Elapsed.TotalMilliseconds),
            ("destination", destinationStopwatch.Elapsed.TotalMilliseconds),
            ("recommendations", recommendationsStopwatch.Elapsed.TotalMilliseconds),
            ("total", totalStopwatch.Elapsed.TotalMilliseconds));

        logger.LogInformation(
            "Mobile discover loaded in {ElapsedMs}ms. Destination={DestinationSlug}; Recommendations={RecommendationCount}.",
            totalStopwatch.Elapsed.TotalMilliseconds,
            destination.Slug,
            recommendations.Count);

        return Ok(new MobileDiscoverDto(
            DateTimeOffset.UtcNow,
            destination,
            recommendations));
    }

    [HttpGet("today")]
    public async Task<ActionResult<TodayDto>> GetToday(
        [FromQuery] DateOnly? date = null,
        [FromQuery] decimal? latitude = null,
        [FromQuery] decimal? longitude = null,
        CancellationToken cancellationToken = default)
    {
        var access = await accessService.GetAsync(HttpContext, cancellationToken);
        if (access is null)
        {
            return Unauthorized();
        }

        var currentLocation = latitude.HasValue && longitude.HasValue
            ? new GeoPointDto(latitude.Value, longitude.Value)
            : null;
        var today = await todayRecommendationService.GetTodayAsync(
            access.User,
            VisibleTripId(access),
            date,
            currentLocation,
            cancellationToken,
            access.Session.AccessMode);

        return today is null ? NotFound() : Ok(today);
    }

    [HttpPost("recommendations/{id:guid}/signals")]
    public async Task<ActionResult<RecommendationSignalResponse>> RecordRecommendationSignal(
        Guid id,
        [FromBody] RecommendationSignalRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await accessService.GetAsync(HttpContext, cancellationToken);
        if (access is null)
        {
            return Unauthorized();
        }

        var response = await todayRecommendationService.RecordSignalAsync(
            access.User,
            id,
            VisibleTripId(access),
            request,
            cancellationToken,
            access.Session.AccessMode);

        return response.Accepted ? Ok(response) : BadRequest(response);
    }

    [HttpGet("bootstrap")]
    public async Task<ActionResult<MobileBootstrapDto>> GetBootstrap(
        [FromQuery] string? destinationSlug = null,
        CancellationToken cancellationToken = default)
    {
        using var operation = DatabaseOperation.Begin("bootstrap", logger);
        var totalStopwatch = Stopwatch.StartNew();

        var userStopwatch = Stopwatch.StartNew();
        var access = await accessService.GetAsync(HttpContext, cancellationToken);
        userStopwatch.Stop();
        if (access is null)
        {
            return Unauthorized();
        }

        var user = access.User;
        var sessionTripId = VisibleTripId(access);
        var destinationStopwatch = Stopwatch.StartNew();
        var destination = string.IsNullOrWhiteSpace(destinationSlug) && sessionTripId.HasValue
            ? await FindDestinationForTripAsync(user.Id, sessionTripId.Value, cancellationToken)
            : await FindDestinationAsync(destinationSlug, cancellationToken);
        destinationStopwatch.Stop();

        if (destination is null)
        {
            return NotFound();
        }

        var entitlements = ToEntitlementsDto(user);
        var recommendationsStopwatch = Stopwatch.StartNew();
        var isFreePreview = RecommendationAccessQuery.IsRestrictedCatalog(access.Session.AccessMode);
        var catalogAvailable = true;
        IReadOnlyList<RecommendationDto> unlockedRecommendations;
        try
        {
            unlockedRecommendations = await GetUnlockedRecommendationsAsync(destination.Id, entitlements, isFreePreview, cancellationToken);
        }
        catch (PlaceSourceUnavailableException)
        {
            catalogAvailable = false;
            unlockedRecommendations = [];
        }
        recommendationsStopwatch.Stop();
        operation.Rows = unlockedRecommendations.Count;

        var packagesStopwatch = Stopwatch.StartNew();
        var packages = await dbContext.TravelPackages
            .AsNoTracking()
            .Where(package => package.DestinationId == destination.Id)
            .OrderBy(package => package.Price)
            .ToListAsync(cancellationToken);
        packagesStopwatch.Stop();

        var scheduleStopwatch = Stopwatch.StartNew();
        var schedule = sessionTripId.HasValue || access.Session.AccessMode == SessionAccessMode.Trip
            ? await FindScheduleAsync(user.Id, sessionTripId, cancellationToken) : null;
        scheduleStopwatch.Stop();
        totalStopwatch.Stop();

        Response.Headers["Server-Timing"] = FormatServerTiming(
            ("session", userStopwatch.Elapsed.TotalMilliseconds),
            ("destination", destinationStopwatch.Elapsed.TotalMilliseconds),
            ("recommendations", recommendationsStopwatch.Elapsed.TotalMilliseconds),
            ("packages", packagesStopwatch.Elapsed.TotalMilliseconds),
            ("schedule", scheduleStopwatch.Elapsed.TotalMilliseconds),
            ("total", totalStopwatch.Elapsed.TotalMilliseconds));

        logger.LogInformation(
            "Mobile bootstrap loaded in {ElapsedMs}ms. Destination={DestinationSlug}; Recommendations={RecommendationCount}; Packages={PackageCount}; HasSchedule={HasSchedule}.",
            totalStopwatch.Elapsed.TotalMilliseconds,
            destination.Slug,
            unlockedRecommendations.Count,
            packages.Count,
            schedule is not null);

        return Ok(new MobileBootstrapDto(
            DateTimeOffset.UtcNow,
            destination,
            entitlements,
            unlockedRecommendations,
            packages.Select(package => ToPackageDto(package, user)).ToList(),
            schedule,
            catalogAvailable));
    }

    [HttpGet("recommendations/{id:guid}")]
    public async Task<ActionResult<RecommendationDto>> GetRecommendationDetail(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "private, no-store";
        var user = await sessionService.GetUserAsync(HttpContext, cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        var recommendation = await FindVisiblePlaceAsync(user, id, cancellationToken);
        if (recommendation is null) return NotFound();
        var favorite = await dbContext.FavoritePlaces.AnyAsync(
            f => f.UserId == user.Id && f.RecommendationId == id, cancellationToken);
        var placeId = PlaceCatalog.StablePlaceId(recommendation);
        Guid? version = placeId is null ? null : await dbContext.PlacePhotos.AsNoTracking()
            .Where(photo => photo.PlaceId == placeId)
            .Select(photo => (Guid?)photo.Version)
            .SingleOrDefaultAsync(cancellationToken);
        return Ok(ToRecommendationDto(recommendation, useSummaryDescription: false) with
        {
            IsFavorite = favorite,
            PhotoVersion = version
        });
    }

    [HttpGet("recommendations/{id:guid}/photo/{version:guid}")]
    public async Task<IActionResult> GetRecommendationPhoto(Guid id, Guid version, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.Vary = "Authorization";
        Response.Headers.XContentTypeOptions = "nosniff";
        var user = await sessionService.GetUserAsync(HttpContext, cancellationToken);
        if (user is null) return Unauthorized();
        var placeId = PlaceCatalog.StablePlaceId(await FindVisiblePlaceAsync(user, id, cancellationToken));
        if (placeId is null) return NotFound();

        // Check the current association before allowing even a conditional response.
        var content = await dbContext.PlacePhotos.AsNoTracking()
            .Where(photo => photo.PlaceId == placeId && photo.Version == version)
            .Select(photo => photo.Content)
            .SingleOrDefaultAsync(cancellationToken);
        if (content is null) return NotFound();
        return File(content, "image/png", lastModified: null,
            entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{version:N}\""));
    }

    [HttpPut("recommendations/{id:guid}/favorite")]
    [HttpDelete("recommendations/{id:guid}/favorite")]
    public async Task<IActionResult> SetFavorite(Guid id, CancellationToken cancellationToken)
    {
        var user = await sessionService.GetUserAsync(HttpContext, cancellationToken);
        if (user is null) return Unauthorized();
        if (HttpMethods.IsDelete(Request.Method))
        {
            // Removing a personal reference must work after a withdrawal or a downgrade.
            if (dbContext.Database.IsRelational())
                await dbContext.FavoritePlaces.Where(f => f.UserId == user.Id && f.RecommendationId == id)
                    .ExecuteDeleteAsync(cancellationToken);
            else if (await dbContext.FavoritePlaces.FindAsync([user.Id, id], cancellationToken) is { } saved)
            {
                dbContext.FavoritePlaces.Remove(saved);
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            return NoContent();
        }
        if (await FindVisiblePlaceAsync(user, id, cancellationToken) is null) return NotFound();

        if (dbContext.Database.IsNpgsql())
            await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "FavoritePlaces" ("UserId", "RecommendationId") VALUES ({user.Id}, {id})
                ON CONFLICT ("UserId", "RecommendationId") DO NOTHING
                """, cancellationToken);
        else if (await dbContext.FavoritePlaces.FindAsync([user.Id, id], cancellationToken) is null)
        {
            dbContext.FavoritePlaces.Add(new() { UserId = user.Id, RecommendationId = id });
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        return NoContent();
    }

    private async Task<Recommendation?> FindVisiblePlaceAsync(AppUser user, Guid id, CancellationToken ct)
    {
        var place = (await PlaceCatalog.ReadAsync(dbContext, placeSource, ct)).Places.FirstOrDefault(item => item.Id == id);
        if (place is null || !IsRecommendationUnlocked(place, ToEntitlementsDto(user))) return null;
        if (RecommendationAccessQuery.IsRestrictedCatalog(await sessionService.GetSessionAccessModeAsync(HttpContext, ct))
            && !await freeTrialAccessService.IsFreeRecommendationAsync(place, ct)) return null;
        return place;
    }

    [HttpGet("docs")]
    public async Task<ActionResult<TravelDocsDto>> GetDocs(CancellationToken cancellationToken = default)
    {
        var accessMode = await sessionService.GetSessionAccessModeAsync(HttpContext, cancellationToken);
        if (accessMode is SessionAccessMode.Builder or SessionAccessMode.BuilderReadOnly)
        {
            return Forbid();
        }

        var user = await sessionService.GetUserAsync(HttpContext, cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        var sessionTripId = await sessionService.GetSessionTripIdAsync(HttpContext, cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var tripsQuery = dbContext.Trips
            .AsNoTracking()
            .AsSplitQuery()
            .Include(existingTrip => existingTrip.Destination)
            .Include(existingTrip => existingTrip.Reservations)
            .Include(existingTrip => existingTrip.Reservations).ThenInclude(reservation => reservation.TripDayBlock)
            .Include(existingTrip => existingTrip.Documents)
            .Where(existingTrip => existingTrip.PublicationStatus == TripPublicationStatus.Published
                && existingTrip.AppUserId == user.Id);

        if (sessionTripId.HasValue)
        {
            tripsQuery = tripsQuery.Where(existingTrip => existingTrip.Id == sessionTripId.Value);
        }

        var trip = await tripsQuery
            .OrderBy(existingTrip => existingTrip.StartsOn < today)
            .ThenBy(existingTrip => existingTrip.StartsOn)
            .FirstOrDefaultAsync(cancellationToken);

        if (trip is null || trip.Destination is null)
        {
            return NotFound();
        }

        var documents = trip.Documents
            .OrderBy(document => document.Category)
            .ThenBy(document => document.SortOrder)
            .ThenBy(document => document.Title)
            .Select(ToTravelDocumentDto)
            .ToList();

        return Ok(new TravelDocsDto(
            trip.Id,
            trip.TravelerName,
            trip.Destination.Name,
            trip.StartsOn,
            trip.EndsOn,
            CreateFlightDocsSection(trip),
            documents.Where(document => document.Category == TravelDocumentCategory.Hotel).ToList(),
            documents.Where(document => document.Category == TravelDocumentCategory.Other).ToList(),
            trip.Reservations
                .Where(reservation => reservation.Type == ReservationType.Lodging)
                .OrderBy(reservation => reservation.Date)
                .ThenBy(reservation => reservation.StartsAt)
                .Select(ToHotelDocDto)
                .ToList()));
    }

    private async Task<TripScheduleDto?> FindScheduleAsync(
        Guid userId,
        Guid? sessionTripId,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var tripsQuery = dbContext.Trips
            .AsNoTracking()
            .Include(existingTrip => existingTrip.Destination)
            .Include(existingTrip => existingTrip.Reservations)
            .Include(existingTrip => existingTrip.Reservations).ThenInclude(reservation => reservation.TripDayBlock)
            .Where(existingTrip => existingTrip.PublicationStatus == TripPublicationStatus.Published
                && existingTrip.AppUserId == userId && !existingTrip.IsArchived);

        if (sessionTripId.HasValue)
        {
            tripsQuery = tripsQuery.Where(existingTrip => existingTrip.Id == sessionTripId.Value);
        }

        var trip = await tripsQuery
            .OrderBy(existingTrip => existingTrip.StartsOn < today)
            .ThenBy(existingTrip => existingTrip.StartsOn)
            .FirstOrDefaultAsync(cancellationToken);

        if (trip is null || trip.Destination is null)
        {
            return null;
        }

        var items = trip.Reservations
            .OrderBy(reservation => reservation.Date)
            .ThenBy(reservation => reservation.StartsAt)
            .Select(TravelerItineraryService.ToDto)
            .ToList();
        return new TripScheduleDto(
            trip.Id,
            trip.TravelerName,
            trip.Destination.Name,
            trip.StartsOn,
            trip.EndsOn,
            items,
            trip.PlanRevision,
            ScheduleReviewAnalyzer.Analyze(items, trip.StartsOn, trip.EndsOn)) { TimeZoneId = trip.TimeZoneId };
    }

    private static FlightDocsSectionDto? CreateFlightDocsSection(Trip trip)
    {
        var flights = trip.Reservations
            .Where(reservation => reservation.Type == ReservationType.Flight)
            .OrderBy(reservation => reservation.Date)
            .ThenBy(reservation => reservation.StartsAt)
            .ToList();

        if (flights.Count == 0)
        {
            return null;
        }

        var splitIndex = flights.Count > 2
            ? (int)Math.Ceiling(flights.Count / 2d)
            : flights.Count;
        var outbound = flights.Take(splitIndex).ToList();
        var inbound = flights.Skip(splitIndex).ToList();
        var journeys = new List<FlightJourneyDto> { CreateFlightJourney("ida", "Ida", outbound) };
        if (inbound.Count > 0)
        {
            journeys.Add(CreateFlightJourney("vuelta", "Vuelta", inbound));
        }

        return new FlightDocsSectionDto(
            flights.FirstOrDefault(flight => !string.IsNullOrWhiteSpace(flight.Airline))?.Airline,
            trip.TravelerName,
            CreateRouteLabel(flights.First(), flights.Last()),
            flights.FirstOrDefault(flight => !string.IsNullOrWhiteSpace(flight.ConfirmationCode))?.ConfirmationCode,
            journeys);
    }

    private static FlightJourneyDto CreateFlightJourney(string id, string label, IReadOnlyList<Reservation> flights)
    {
        return new FlightJourneyDto(
            id,
            label,
            CreateRouteLabel(flights.First(), flights.Last()),
            flights.Select((flight, index) => ToFlightLegDto(
                flight,
                index > 0 ? flights[index - 1] : null)).ToList());
    }

    private static FlightLegDto ToFlightLegDto(Reservation flight, Reservation? previousFlight)
    {
        var arriveDate = flight.EndsOn ?? flight.Date;
        return new FlightLegDto(
            flight.Id,
            flight.Date,
            flight.StartsAt,
            arriveDate,
            flight.EndsAt,
            flight.FlightNumber,
            CreateDurationLabel(flight.Date, flight.StartsAt, arriveDate, flight.EndsAt),
            null,
            CreateAirportLabel(flight.OriginName, flight.OriginAirport),
            CreateAirportLabel(flight.DestinationName, flight.DestinationAirport),
            CreateConnectionNote(previousFlight, flight));
    }

    private static string? CreateConnectionNote(Reservation? previousFlight, Reservation flight)
    {
        if (previousFlight?.EndsAt is null)
        {
            return null;
        }

        var previousEndDate = previousFlight.EndsOn ?? previousFlight.Date;
        var previousEnd = previousEndDate.ToDateTime(previousFlight.EndsAt.Value);
        var nextStart = flight.Date.ToDateTime(flight.StartsAt);
        if (nextStart <= previousEnd)
        {
            return null;
        }

        var layover = nextStart - previousEnd;
        var place = !string.IsNullOrWhiteSpace(previousFlight.DestinationName)
            ? previousFlight.DestinationName
            : previousFlight.DestinationAirport;

        return string.IsNullOrWhiteSpace(place)
            ? $"Escala · {FormatDuration(layover)}"
            : $"Escala en {place} · {FormatDuration(layover)}";
    }

    private static string? CreateDurationLabel(
        DateOnly date,
        TimeOnly startsAt,
        DateOnly endsOn,
        TimeOnly? endsAt)
    {
        if (!endsAt.HasValue)
        {
            return null;
        }

        var duration = endsOn.ToDateTime(endsAt.Value) - date.ToDateTime(startsAt);
        return duration <= TimeSpan.Zero ? null : FormatDuration(duration);
    }

    private static string FormatDuration(TimeSpan duration)
    {
        var hours = (int)duration.TotalHours;
        return duration.Minutes == 0
            ? $"{hours}h"
            : $"{hours}h {duration.Minutes:00}m";
    }

    private static string CreateRouteLabel(Reservation firstFlight, Reservation lastFlight)
    {
        return $"{CreatePlaceLabel(firstFlight.OriginName, firstFlight.OriginAirport)} -> {CreatePlaceLabel(lastFlight.DestinationName, lastFlight.DestinationAirport)}";
    }

    private static string CreateAirportLabel(string? name, string? airport)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return airport ?? string.Empty;
        }

        return string.IsNullOrWhiteSpace(airport)
            ? name
            : $"{airport} · {name}";
    }

    private static string CreatePlaceLabel(string? name, string? fallback)
    {
        return string.IsNullOrWhiteSpace(name)
            ? fallback ?? string.Empty
            : name;
    }

    private static TravelDocumentDto ToTravelDocumentDto(TravelDocument document) =>
        new(
            document.Id,
            document.Category,
            document.Title,
            document.Subtitle,
            document.FileUrl,
            document.SortOrder);

    private static TravelHotelDocDto ToHotelDocDto(Reservation reservation) =>
        new(
            reservation.Id,
            reservation.City,
            string.IsNullOrWhiteSpace(reservation.LocationName)
                ? reservation.Title
                : reservation.LocationName,
            CreateHotelDateRange(reservation),
            string.IsNullOrWhiteSpace(reservation.ConfirmationCode) ? null : reservation.ConfirmationCode,
            string.IsNullOrWhiteSpace(reservation.Address) ? null : reservation.Address);

    private static string CreateHotelDateRange(Reservation reservation)
    {
        var start = reservation.Date.ToString("dd/MM");
        return reservation.EndsOn.HasValue
            ? $"{start} - {reservation.EndsOn.Value:dd/MM}"
            : start;
    }

    private static TravelPackageDto ToPackageDto(TravelPackage package, AppUser user)
    {
        var activeEntitlements = GetActiveEntitlements(user);
        var requiredAccessLevel = ContentAccessLevel.Paid;
        var isUnlocked = activeEntitlements.Any(entitlement => entitlement.TravelPackageId == package.Id)
            || activeEntitlements.Any(entitlement =>
                entitlement.AccessLevel == ContentAccessLevel.Subscription
                && entitlement.DestinationId == package.DestinationId);

        return new TravelPackageDto(
            package.Id,
            package.DestinationId,
            package.Name,
            package.Slug,
            package.Description,
            package.Price,
            package.Currency,
            package.IsSubscription,
            requiredAccessLevel,
            isUnlocked);
    }

    private static UserEntitlementsDto ToEntitlementsDto(AppUser user)
    {
        var activeEntitlements = GetActiveEntitlements(user)
            .OrderBy(entitlement => entitlement.AccessLevel)
            .ThenBy(entitlement => entitlement.GrantedAt)
            .ToList();

        return UserEntitlementProjection.Map(user, activeEntitlements);
    }

    private static List<UserEntitlement> GetActiveEntitlements(AppUser user)
    {
        var now = DateTimeOffset.UtcNow;
        return user.Entitlements
            .Where(entitlement => entitlement.ExpiresAt is null || entitlement.ExpiresAt > now)
            .ToList();
    }

    private async Task<DestinationSummaryDto?> FindDestinationAsync(
        string? destinationSlug,
        CancellationToken cancellationToken)
    {
        var destinationsQuery = dbContext.Destinations
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(destinationSlug))
        {
            destinationsQuery = destinationsQuery
                .Where(existingDestination => existingDestination.Slug == destinationSlug);
        }

        return await destinationsQuery
            .OrderBy(existingDestination => existingDestination.Name)
            .Select(existingDestination => new DestinationSummaryDto(
                existingDestination.Id,
                existingDestination.Name,
                existingDestination.Slug,
                existingDestination.Country,
                existingDestination.HeroImageUrl,
                existingDestination.ShortDescription))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<DestinationSummaryDto?> FindDestinationForTripAsync(
        Guid userId,
        Guid tripId,
        CancellationToken cancellationToken)
    {
        return await dbContext.Trips
            .AsNoTracking()
            .Where(trip => trip.PublicationStatus == TripPublicationStatus.Published
                && trip.Id == tripId
                && trip.AppUserId == userId)
            .Include(trip => trip.Destination)
            .Select(trip => trip.Destination == null
                ? null
                : new DestinationSummaryDto(
                    trip.Destination.Id,
                    trip.Destination.Name,
                    trip.Destination.Slug,
                    trip.Destination.Country,
                    trip.Destination.HeroImageUrl,
                    trip.Destination.ShortDescription))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<RecommendationDto>> GetUnlockedRecommendationsAsync(
        Guid destinationId,
        UserEntitlementsDto entitlements,
        bool freePreviewOnly,
        CancellationToken cancellationToken)
    {
        var catalog = (await PlaceCatalog.ReadAsync(dbContext, placeSource, cancellationToken)).Places.AsQueryable()
            .UnlockedFor(destinationId, entitlements);
        if (freePreviewOnly) catalog = catalog.ForFreePreview();
        return catalog.OrderBy(r => r.Title).ThenBy(r => r.Id).AsEnumerable()
            .Select(r => ToRecommendationDto(r, useSummaryDescription: false) with
            {
                PackageIds = r.Packages.Select(p => p.Id).ToList()
            }).ToList();
    }

    private static RecommendationDto ToRecommendationDto(
        Recommendation recommendation,
        bool useSummaryDescription)
    {
        var dto = RecommendationPresentation.ToDto(recommendation);
        return useSummaryDescription ? dto with { Description = CreateSummaryDescription(dto.Description) } : dto;
    }

    internal static RecommendationDto ToRecommendationDtoForInternalUse(Recommendation recommendation) =>
        ToRecommendationDto(recommendation, useSummaryDescription: true);

    private static string CreateSummaryDescription(string description)
    {
        const int maxLength = 96;
        var normalized = string.Join(
            ' ',
            description.Split(['\r', '\n', '\t', ' '], StringSplitOptions.RemoveEmptyEntries));

        return normalized.Length <= maxLength
            ? normalized
            : $"{normalized[..maxLength].TrimEnd()}...";
    }

    private static bool IsRecommendationUnlocked(Recommendation recommendation, UserEntitlementsDto entitlements)
    {
        return ContentAccessPolicy.IsRecommendationUnlocked(
            entitlements,
            recommendation.AccessLevel,
            recommendation.DestinationId,
            recommendation.Packages.Select(package => package.Id).ToList());
    }

    private static Guid? VisibleTripId(TravelerAccessContext access) =>
        access.Session.AccessMode == SessionAccessMode.FreeMapPreview
            && access.TrialAccess?.State is not (TrialAccessState.NotStarted or TrialAccessState.Editing or TrialAccessState.ReadOnly)
            ? null : access.TripId;

    private static string FormatServerTiming(params (string Name, double DurationMs)[] timings)
    {
        return string.Join(", ", timings.Select(timing =>
            FormattableString.Invariant($"{timing.Name};dur={timing.DurationMs:0.##}")));
    }
}
