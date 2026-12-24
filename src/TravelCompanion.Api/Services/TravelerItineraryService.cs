using Microsoft.EntityFrameworkCore;
using System.Data;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

public sealed class TravelerItineraryService(
    TravelCompanionDbContext dbContext,
    TravelerAccessService accessService,
    FreeTrialAccessService? freeTrialAccessService = null,
    ProductAnalyticsService? analytics = null,
    IPlaceSource? placeSource = null)
{
    public async Task<ItineraryItemMutationResponse> CreateAsync(
        HttpContext httpContext,
        ItineraryItemMutationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (DbExecutionStrategy.ShouldExecute(dbContext))
            return await DbExecutionStrategy.ExecuteAsync(dbContext,
                () => CreateAsync(httpContext, request, cancellationToken), cancellationToken);
        var access = await accessService.GetAsync(httpContext, cancellationToken);
        await RequireActiveTrialEditingAsync(access, cancellationToken);
        if (access is null || !access.Capabilities.CanEditItinerary || access.TripId is null)
        {
            throw new UnauthorizedAccessException();
        }
        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken) : null;
        await LockAndCheckAccessAsync(access, request.ExpectedTripId, cancellationToken);

        var key = request.IdempotencyKey.Trim();
        var externalId = $"traveler-{key}";
        // A calendar UID intentionally identifies the same imported event across edits to the source file.
        var creationHash = CalendarExchange.IsImportKey(key) ? null : ItineraryCreationIdentity.ContentHash(request);
        var priorResult = await dbContext.Reservations
            .AsNoTracking()
            .Include(item => item.TripDayBlock)
            .Where(item => item.TripId == access.TripId
                && item.Trip!.AppUserId == access.User.Id
                && item.ExternalId == externalId)
            .Select(item => new { Item = item, Revision = item.Trip!.PlanRevision })
            .SingleOrDefaultAsync(cancellationToken);
        if (priorResult is not null)
        {
            return Replay(priorResult.Item, priorResult.Revision);
        }

        var periodKey = ResolvePeriod(request);
        var (trip, block) = await LoadEditableContextAsync(httpContext, request.Date, periodKey, request.ExpectedRevision, cancellationToken);
        var existing = trip.Reservations.FirstOrDefault(item => item.ExternalId == externalId);
        if (existing is not null)
        {
            return Replay(existing, trip.PlanRevision);
        }

        request = TripTransfer.Normalize(httpContext, trip, request);
        ValidatePersonalReservation(httpContext, request);
        Recommendation? recommendation = null;
        if (request.RecommendationId.HasValue)
        {
            var now = DateTimeOffset.UtcNow;
            var entitlements = UserEntitlementProjection.Map(access.User, access.User.Entitlements
                .Where(e => e.ExpiresAt is null || e.ExpiresAt > now).ToList());
            var available = (await PlaceCatalog.ReadAsync(dbContext, placeSource, cancellationToken)).Places.AsQueryable()
                .UnlockedFor(trip.DestinationId, entitlements).Where(item => !item.IsCatalogArchived);
            if (access.Session.AccessMode == SessionAccessMode.FreeMapPreview)
                available = available.ForFreePreview();
            recommendation = available.FirstOrDefault(item => item.Id == request.RecommendationId);
        }
        if (request.RecommendationId.HasValue && recommendation is null)
        {
            throw new InvalidOperationException("La recomendacion no esta disponible para este viaje.");
        }
        if (access.Session.AccessMode == SessionAccessMode.FreeMapPreview && recommendation is null)
        {
            throw new InvalidOperationException("En la prueba gratuita solo puedes agregar recomendaciones de la selección gratuita.");
        }

        var period = TripPlanPeriods.Find(periodKey)!;
        var startsAt = request.UseExactTime ? request.StartsAt ?? period.StartsAt : period.StartsAt;
        var duration = request.DurationMinutes;
        if (duration is null && request.EndsAt is null && recommendation?.SuggestedDurationMinutes is > 0 and <= 1440)
            duration = recommendation.SuggestedDurationMinutes;
        var timeZoneId = ResolveTimeZone(request, trip.TimeZoneId);
        var overlap = ItineraryTimeValidation.HasOverlap(httpContext, trip, request, timeZoneId, duration, null,
            access.Session.AccessMode == SessionAccessMode.FreeMapPreview);
        if (overlap && !request.ConfirmOverlap)
        {
            return Overlap(httpContext, trip);
        }

        var isGooglePlace = recommendation is null && !string.IsNullOrWhiteSpace(request.GooglePlaceId);
        var isFirstTravelerItem = !trip.Reservations.Any(existingItem => existingItem.Owner == ItineraryItemOwner.Traveler);
        var item = new Reservation
        {
            Id = Guid.NewGuid(),
            ExternalId = externalId,
            CreationRequestHash = creationHash,
            CreationRevision = trip.PlanRevision + 1,
            TripId = trip.Id,
            TripDayBlockId = block.Id,
            TripDayBlock = block,
            Type = ReservationType.Event,
            Owner = ItineraryItemOwner.Traveler,
            ItemSource = recommendation is not null ? ItineraryItemSource.YukuRecommendation
                : isGooglePlace ? ItineraryItemSource.GooglePlace
                : ItineraryItemSource.Manual,
            TimePrecision = request.UseExactTime ? ItineraryTimePrecision.Exact : ItineraryTimePrecision.PeriodOnly,
            Flexibility = ItineraryFlexibility.FixedByTraveler,
            DurationMinutes = duration,
            ProviderPlaceId = request.GooglePlaceId?.Trim(),
            Date = request.Date,
            StartsAt = startsAt,
            EndsAt = request.UseExactTime ? request.EndsAt : null,
            TimeZoneId = timeZoneId,
            Title = recommendation?.Title ?? request.Title.Trim(),
            City = request.TransferDestinationCity is not null ? request.City!
                : recommendation?.Neighborhood.Split(',')[0].Trim() ?? request.City?.Trim() ?? block.TripDayPlan?.City ?? string.Empty,
            TransferDestinationCity = request.TransferDestinationCity,
            LocationName = recommendation?.Title ?? request.LocationName?.Trim() ?? request.Title.Trim(),
            Address = request.Address?.Trim() ?? recommendation?.Neighborhood ?? string.Empty,
            ConfirmationCode = string.Empty,
            Notes = request.Notes?.Trim() ?? string.Empty,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            SourceName = itemSourceLabel(recommendation, request.GooglePlaceId),
            SourceUrl = recommendation?.SourceUrl,
            SortOrder = trip.Reservations.Where(existingItem => existingItem.TripDayBlockId == block.Id).Select(existingItem => existingItem.SortOrder).DefaultIfEmpty().Max() + 1
        };
        if (recommendation is not null) item.CapturePlace(recommendation);
        ApplyPersonalReservation(item, request);
        dbContext.Reservations.Add(item);
        trip.PlanRevision++;
        trip.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await JournalService.SyncLegacyAsync(dbContext, trip, item, cancellationToken);
        // Catalog I/O may have outlived the initiating session.
        await CheckAccessAsync(access, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (isFirstTravelerItem && analytics is not null)
            await analytics.RecordServerEventAsync(access.User.Id, trip.Id, "first_item_saved", "itinerary", null, cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return new(true, ProductLanguage.Text(httpContext, "Added to your itinerary.", "Agregado a tu itinerario."),
            trip.PlanRevision, ToDto(item)) { CreationRevision = item.CreationRevision };

        ItineraryItemMutationResponse Replay(Reservation saved, int revision)
        {
            if (saved.CreationRequestHash is { } original && original != creationHash)
                return new(false, ProductLanguage.Text(httpContext,
                    "This action already saved a different plan. Reload your itinerary.",
                    "Esta acción ya guardó un plan diferente. Vuelve a cargar tu itinerario."), revision);
            return new(true, ProductLanguage.Text(httpContext, "Already in your itinerary.", "El lugar ya estaba en tu itinerario."),
                revision, ToDto(saved)) { CreationRevision = saved.CreationRevision };
        }

        static string itemSourceLabel(Recommendation? recommendation, string? googlePlaceId) => recommendation is not null
            ? "YUKU Japan"
            : !string.IsNullOrWhiteSpace(googlePlaceId) ? "Google Places" : "Traveler";
    }

    public async Task<ItineraryItemMutationResponse> UpdateAsync(
        HttpContext httpContext,
        Guid id,
        ItineraryItemMutationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (DbExecutionStrategy.ShouldExecute(dbContext))
            return await DbExecutionStrategy.ExecuteAsync(dbContext,
                () => UpdateAsync(httpContext, id, request, cancellationToken), cancellationToken);
        var access = await accessService.GetAsync(httpContext, cancellationToken);
        await RequireActiveTrialEditingAsync(access, cancellationToken);
        if (access is null || !access.Capabilities.CanEditItinerary || access.TripId is null)
            throw new UnauthorizedAccessException();
        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken) : null;
        await LockAndCheckAccessAsync(access, request.ExpectedTripId, cancellationToken);
        var periodKey = ResolvePeriod(request);
        var (trip, block) = await LoadEditableContextAsync(httpContext, request.Date, periodKey, request.ExpectedRevision, cancellationToken);
        var item = trip.Reservations.SingleOrDefault(existing => existing.Id == id)
            ?? throw new KeyNotFoundException();
        EnsureTravelerOwned(item);
        if (access.Session.AccessMode == SessionAccessMode.FreeMapPreview)
            await freeTrialAccessService!.RequirePlanningDateAsync(access.User.Id, trip.Id, item.Date, cancellationToken);
        request = TripTransfer.Normalize(httpContext, trip, request, id);
        ValidatePersonalReservation(httpContext, request, item.PlanningKind == ScheduleItemKind.TravelerReservation);
        var period = TripPlanPeriods.Find(periodKey)!;
        var timeZoneId = ResolveTimeZone(request, item.TimeZoneId ?? trip.TimeZoneId);
        var duration = request.DurationMinutes;
        if (duration is null && request.EndsAt is null && item.DurationMinutes is > 0 and <= 1440)
            duration = item.DurationMinutes;
        if (ItineraryTimeValidation.HasOverlap(httpContext, trip, request, timeZoneId, duration, id,
            access.Session.AccessMode == SessionAccessMode.FreeMapPreview) && !request.ConfirmOverlap)
            return Overlap(httpContext, trip);
        BuilderSetupTransfers.Detach(trip, item);
        item.TimeZoneId = timeZoneId;
        item.TripDayBlockId = block.Id;
        item.TripDayBlock = block;
        item.Date = request.Date;
        item.StartsAt = request.UseExactTime ? request.StartsAt ?? period.StartsAt : period.StartsAt;
        item.EndsAt = request.UseExactTime ? request.EndsAt : null;
        item.TimePrecision = request.UseExactTime ? ItineraryTimePrecision.Exact : ItineraryTimePrecision.PeriodOnly;
        // Editing does not change the item's origin or release a protected reservation.
        if ((item.SourceName != "Travel Assistant" || request.TransferDestinationCity is not null)
            && item.Flexibility != ItineraryFlexibility.ConfirmedReservation)
            item.Flexibility = ItineraryFlexibility.FixedByTraveler;
        item.DurationMinutes = duration;
        item.Title = request.Title.Trim();
        item.City = request.City?.Trim() ?? block.TripDayPlan?.City ?? item.City;
        item.TransferDestinationCity = request.TransferDestinationCity;
        item.LocationName = request.LocationName?.Trim() ?? request.Title.Trim();
        item.Address = request.Address?.Trim() ?? string.Empty;
        if (!request.PreservePersonalNotes) item.Notes = request.Notes?.Trim() ?? string.Empty;
        if (!item.RecommendationId.HasValue)
        {
            var googlePlaceId = request.GooglePlaceId?.Trim();
            if (!string.IsNullOrWhiteSpace(googlePlaceId))
            {
                var sameGooglePlace = item.ItemSource == ItineraryItemSource.GooglePlace
                    && string.Equals(item.ProviderPlaceId, googlePlaceId, StringComparison.Ordinal);
                item.ItemSource = ItineraryItemSource.GooglePlace;
                item.ProviderPlaceId = googlePlaceId;
                item.Latitude = request.Latitude ?? (sameGooglePlace ? item.Latitude : null);
                item.Longitude = request.Longitude ?? (sameGooglePlace ? item.Longitude : null);
                item.SourceName = "Google Places";
                item.SourceUrl = null;
            }
            else
            {
                item.ItemSource = ItineraryItemSource.Manual;
                item.ProviderPlaceId = null;
                item.Latitude = request.Latitude;
                item.Longitude = request.Longitude;
                item.SourceName = "Traveler";
                item.SourceUrl = null;
            }
        }
        ApplyPersonalReservation(item, request);
        trip.PlanRevision++;
        trip.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await JournalService.SyncLegacyAsync(dbContext, trip, item, cancellationToken);
        await CheckAccessAsync(access, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return new(true, "Itinerario actualizado.", trip.PlanRevision, ToDto(item));
    }

    public async Task<ItineraryItemMutationResponse> DeleteAsync(
        HttpContext httpContext,
        Guid id,
        int expectedRevision,
        CancellationToken cancellationToken = default,
        bool undo = false,
        Guid? expectedTripId = null)
    {
        if (DbExecutionStrategy.ShouldExecute(dbContext))
            return await DbExecutionStrategy.ExecuteAsync(dbContext,
                () => DeleteAsync(httpContext, id, expectedRevision, cancellationToken, undo, expectedTripId), cancellationToken);
        var access = await accessService.GetAsync(httpContext, cancellationToken);
        await RequireActiveTrialEditingAsync(access, cancellationToken);
        if (access is null || !access.Capabilities.CanEditItinerary || access.TripId is null)
        {
            throw new UnauthorizedAccessException();
        }
        if (undo && !expectedTripId.HasValue) throw new UnauthorizedAccessException();
        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken) : null;
        await LockAndCheckAccessAsync(access, expectedTripId, cancellationToken);

        var trip = await dbContext.Trips.Include(item => item.Reservations)
            .Include(item => item.Reservations).ThenInclude(reservation => reservation.TripDayBlock)
            .SingleAsync(item => item.Id == access.TripId && item.AppUserId == access.User.Id, cancellationToken);
        var item = trip.Reservations.SingleOrDefault(existing => existing.Id == id) ?? throw new KeyNotFoundException();
        EnsureRevision(trip, expectedRevision);
        EnsureTravelerOwned(item);
        if (undo)
        {
            if (item.CreationRequestHash is null || item.TransferDestinationCity is not null
                || item.ItemSource is not (ItineraryItemSource.YukuRecommendation or ItineraryItemSource.GooglePlace))
                throw new UnauthorizedAccessException();
            if (item.CreationRevision != expectedRevision) throw new BuilderRevisionConflictException(trip.PlanRevision);
        }
        if (access.Session.AccessMode == SessionAccessMode.FreeMapPreview)
            await freeTrialAccessService!.RequirePlanningDateAsync(access.User.Id, trip.Id, item.Date, cancellationToken);
        BuilderSetupTransfers.Detach(trip, item);
        dbContext.Reservations.Remove(item);
        trip.PlanRevision++;
        trip.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await JournalService.SyncLegacyAsync(dbContext, trip, item, cancellationToken);
        await CheckAccessAsync(access, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return new(true, ProductLanguage.Text(httpContext, "Visit removed.", "Visita eliminada."),
            trip.PlanRevision, DeletedItemId: id);
    }

    private async Task<(Trip Trip, TripDayBlock Block)> LoadEditableContextAsync(
        HttpContext httpContext,
        DateOnly date,
        string periodKey,
        int expectedRevision,
        CancellationToken cancellationToken)
    {
        var access = await accessService.GetAsync(httpContext, cancellationToken);
        await RequireActiveTrialEditingAsync(access, cancellationToken);
        if (access is null || !access.Capabilities.CanEditItinerary || access.TripId is null)
        {
            throw new UnauthorizedAccessException();
        }

        var period = TripPlanPeriods.Find(periodKey) ?? throw new ArgumentException("Momento del dia invalido.");
        var trip = await dbContext.Trips
            .Include(item => item.Reservations)
            .Include(item => item.Reservations).ThenInclude(reservation => reservation.TripDayBlock)
            .Include(item => item.DayPlans).ThenInclude(day => day.Blocks)
            .SingleAsync(item => item.Id == access.TripId && item.AppUserId == access.User.Id && item.ExperienceMode == ExperienceMode.SelfServiceBuilder, cancellationToken);
        EnsureRevision(trip, expectedRevision);
        if (date == default || date < trip.StartsOn || date > trip.EndsOn)
        {
            throw new ArgumentException("La fecha esta fuera del viaje.");
        }

        if (access.Session.AccessMode == SessionAccessMode.FreeMapPreview)
            await freeTrialAccessService!.RequirePlanningDateAsync(access.User.Id, trip.Id, date, cancellationToken);

        var block = trip.DayPlans.Single(day => day.Date == date).Blocks.Single(item => item.PeriodKey == period.Key);
        return (trip, block);
    }

    private async Task RequireActiveTrialEditingAsync(
        TravelerAccessContext? access,
        CancellationToken cancellationToken)
    {
        if (access?.Session.AccessMode == SessionAccessMode.FreeMapPreview)
        {
            await (freeTrialAccessService?.RequireEditingAsync(access.User.Id, startIfNeeded: false, cancellationToken)
                ?? throw new UnauthorizedAccessException());
        }
    }

    public static ScheduleItemKind ResolveKind(bool exact, bool place) => place
        ? ScheduleItemKind.Recommendation
        : ScheduleItemKind.ManualEvent;

    public static ScheduleItemKind ResolveKind(bool place, ItineraryFlexibility flexibility) =>
        flexibility == ItineraryFlexibility.ConfirmedReservation
            ? ScheduleItemKind.ConfirmedReservation
            : place ? ScheduleItemKind.Recommendation : ScheduleItemKind.ManualEvent;

    internal static string ResolveTimeZone(ItineraryItemMutationRequest request, string fallback)
    {
        var id = request.UseExactTime ? request.TimeZoneId ?? fallback : fallback;
        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        { throw new ArgumentException("La zona horaria de la reserva no es válida."); }
        if (request.UseExactTime && request.StartsAt is { } time)
        {
            bool IsAmbiguousOrInvalid(TimeOnly value)
            {
                var local = request.Date.ToDateTime(value, DateTimeKind.Unspecified);
                return zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local);
            }
            if (IsAmbiguousOrInvalid(time) || request.TransferDestinationCity is not null
                && request.EndsAt is { } arrival && IsAmbiguousOrInvalid(arrival))
                throw new ArgumentException("Ese horario coincide con un cambio de hora. Elige otra hora de inicio.");
        }
        return zone.Id;
    }

    private static string ResolvePeriod(ItineraryItemMutationRequest request)
    {
        if (request.UseExactTime && request.StartsAt is null) throw new ArgumentException("Indica la hora de inicio.");
        return request.PeriodKey;
    }

    private static void EnsureRevision(Trip trip, int expectedRevision)
    {
        if (trip.PlanRevision != expectedRevision)
        {
            throw new BuilderRevisionConflictException(trip.PlanRevision);
        }
    }

    private static void ValidatePersonalReservation(HttpContext context, ItineraryItemMutationRequest request, bool wasPersonal = false)
    {
        if ((request.IsPersonalReservation ?? wasPersonal) && (!request.UseExactTime || request.StartsAt is null))
            throw new ArgumentException(ProductLanguage.Text(context, "Choose your booking time.", "Elegí la hora de tu reserva."));
        if (!TravelerReservationPolicy.IsValidCode(request.ConfirmationCode)
            || request.IsPersonalReservation != true && !string.IsNullOrWhiteSpace(request.ConfirmationCode))
            throw new ArgumentException(ProductLanguage.Text(context,
                "Check the reservation and its confirmation code.", "Revisá la reserva y su código de confirmación."));
    }

    private static void ApplyPersonalReservation(Reservation item, ItineraryItemMutationRequest request)
    {
        // Other itinerary actions may move a stop without editing its booking details.
        var wasPersonal = item.PlanningKind == ScheduleItemKind.TravelerReservation;
        if (request.IsPersonalReservation ?? wasPersonal)
        {
            item.PlanningKind = ScheduleItemKind.TravelerReservation;
            item.Flexibility = ItineraryFlexibility.ConfirmedReservation;
            if (request.IsPersonalReservation == true)
                item.ConfirmationCode = request.ConfirmationCode?.Trim() ?? string.Empty;
            return;
        }
        if (wasPersonal)
        {
            item.ConfirmationCode = string.Empty;
            item.Flexibility = ItineraryFlexibility.FixedByTraveler;
        }
        item.PlanningKind = ResolveKind(item.RecommendationId.HasValue || item.ItemSource == ItineraryItemSource.GooglePlace,
            item.Flexibility);
    }

    private static void EnsureTravelerOwned(Reservation item)
    {
        if (!TravelerReservationPolicy.CanEdit(item.Owner, item.Type, item.PlanningKind, item.Flexibility, item.ConfirmationCode))
        {
            throw new UnauthorizedAccessException("Curated itinerary items cannot be edited from the app.");
        }
    }

    private static ItineraryItemMutationResponse Overlap(HttpContext httpContext, Trip trip) =>
        new(false, ProductLanguage.Text(httpContext, "This time overlaps another plan. Choose another time or confirm.",
            "Ese horario coincide con otro plan. Elegí otra hora o confirmá."), trip.PlanRevision, HasOverlap: true);

    private async Task LockAndCheckAccessAsync(TravelerAccessContext access, Guid? expectedTripId, CancellationToken ct)
    {
        if (access.TripId is not Guid tripId || expectedTripId.HasValue && expectedTripId != tripId)
            throw new UnauthorizedAccessException();
        await TripConcurrencyLock.LockAsync(dbContext, tripId, ct);
        await CheckAccessAsync(access, ct);
    }

    // READ COMMITTED plus the trip row lock serializes writers while allowing
    // this check to see a revocation committed during the wait.
    private async Task CheckAccessAsync(TravelerAccessContext access, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var trial = access.Session.AccessMode == SessionAccessMode.FreeMapPreview;
        var valid = await dbContext.AppUserSessions.AsNoTracking().AnyAsync(s =>
            s.Id == access.Session.SessionId && s.UserId == access.User.Id && s.User!.DeletedAtUtc == null
            && s.TripId == access.TripId && s.Trip!.AppUserId == s.UserId && !s.Trip.IsArchived
            && s.Trip.ExperienceMode == ExperienceMode.SelfServiceBuilder
            && s.AccessMode == access.Session.AccessMode && s.RevokedAt == null && s.ExpiresAt > now
            && dbContext.BuilderAccessGrants.Any(g => g.AppUserId == s.UserId && g.TripId == s.TripId
                && g.IsTrial == trial && g.Status == BuilderAccessStatus.Active && g.RevokedAtUtc == null
                && (!g.ExpiresAtUtc.HasValue || g.ExpiresAtUtc > now)
                && (!trial || g.FreePolicy == FreeAccessPolicy.PersistentFree
                    || (!g.TrialEditingExpiresAtUtc.HasValue || g.TrialEditingExpiresAtUtc > now)
                    && (!g.TrialDraftExpiresAtUtc.HasValue || g.TrialDraftExpiresAtUtc > now))), ct);
        if (!valid) throw new UnauthorizedAccessException();
    }

    public static ScheduleItemDto ToDto(Reservation item) => new(
        item.Id, item.RecommendationId, item.Type, item.Date, item.StartsAt, item.EndsOn, item.EndsAt,
        item.Title, item.City, item.LocationName, item.Address, item.ConfirmationCode, item.Notes,
        item.Airline, item.FlightNumber, item.OriginName, item.DestinationName, item.OriginAirport,
        item.DestinationAirport, item.PlanningKind, item.Owner, item.ItemSource, item.TimePrecision,
        item.SortOrder, item.ProviderPlaceId ?? item.Recommendation?.ProviderPlaceId,
        item.Latitude ?? item.Recommendation?.Latitude, item.Longitude ?? item.Recommendation?.Longitude,
        item.Flexibility, item.DurationMinutes, item.ReminderEnabled, item.TimeZoneId, item.TransferDestinationCity)
    {
        PeriodKey = item.TripDayBlock?.PeriodKey,
        ReminderAtUtc = item.ReminderAtUtc,
        CuratedNotes = item.Recommendation is { } recommendation
            ? RecommendationPresentation.ToDto(recommendation).DisplayDescription
            : System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en"
                ? item.CuratedNotesEn ?? item.CuratedNotes : item.CuratedNotes,
        CanAdapt = ItineraryPlanningPolicy.CanReplace(item)
    };
}
