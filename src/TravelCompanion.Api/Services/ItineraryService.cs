using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

public sealed class ItineraryService(
    TravelCompanionDbContext dbContext,
    FreeTrialAccessService? freeTrialAccessService = null,
    ProductAnalyticsService? analytics = null,
    IPlaceSource? placeSource = null) : IItineraryService
{
    public async Task<SaveItineraryItemResponse> SaveItineraryItemAsync(
        AppUser user,
        SaveItineraryItemRequest request,
        CancellationToken cancellationToken,
        Func<CancellationToken, Task<TravelerAccessContext?>>? refreshAccess = null)
    {
        if (DbExecutionStrategy.ShouldExecute(dbContext))
            return await DbExecutionStrategy.ExecuteAsync(dbContext,
                () => SaveItineraryItemAsync(user, request, cancellationToken, refreshAccess), cancellationToken);
        var catalog = await PlaceCatalog.ReadAsync(dbContext, placeSource, cancellationToken);
        var recommendation = catalog.Places.FirstOrDefault(item => item.Id == request.RecommendationId);

        if (recommendation is null || recommendation.Destination is null)
        {
            return new SaveItineraryItemResponse(false, "No encontre esa recomendacion para guardarla.", null);
        }

        const string unavailable = "No encontre un viaje propio para esa fecha y destino.";
        if (request.ExpectedTripId is not { } tripId) return new(false, unavailable, null);

        // Take the same trip lock as the editor before reading the revision. Under READ COMMITTED
        // the queries after the wait see the winning writer's reservation and revision together.
        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, cancellationToken) : null;
        try { await TripConcurrencyLock.LockAsync(dbContext, tripId, cancellationToken); }
        catch (KeyNotFoundException) { return new(false, unavailable, null); }

        // A context without execution-strategy retries can still track the pre-lock trip graph.
        if (transaction is not null) dbContext.ChangeTracker.Clear();
        bool isTrial;
        if (refreshAccess is not null)
        {
            // Reuse the same authenticated trip and permissions revalidated after waiting.
            var access = await refreshAccess(cancellationToken);
            if (access is null || access.User.Id != user.Id || access.User.DeletedAtUtc.HasValue
                || access.TripId != tripId || !access.Capabilities.CanEditItinerary
                || access.Capabilities.RequiresTripSetup) return new(false, unavailable, null);
            user = access.User;
            isTrial = access.Session.AccessMode == SessionAccessMode.FreeMapPreview;
        }
        else
        {
            if (transaction is not null)
            {
                var currentUser = await dbContext.AppUsers.AsNoTracking().Include(item => item.Entitlements)
                    .SingleOrDefaultAsync(item => item.Id == user.Id && item.DeletedAtUtc == null, cancellationToken);
                if (currentUser is null) return new(false, unavailable, null);
                user = currentUser;
            }
            var grant = freeTrialAccessService is null
                ? null : await freeTrialAccessService.GetTripGrantAsync(user.Id, tripId, cancellationToken);
            if (grant is not null && !freeTrialAccessService!.ToStatus(grant).CanEdit) return new(false, unavailable, null);
            isTrial = grant is not null;
        }
        if (isTrial)
        {
            // Apply the same preview filter to the catalog already fetched outside the trip lock.
            if (!catalog.Places.AsQueryable().ForFreePreview().Any(item =>
                    item.Id == recommendation.Id && item.DestinationId == recommendation.DestinationId))
                return new(false, "En la prueba gratuita solo puedes guardar lugares de la selección gratuita.", null);
        }

        var selectedTrip = dbContext.Trips.Where(existing =>
            existing.Id == tripId
            && existing.AppUserId == user.Id
            && !existing.IsArchived
            && existing.PublicationStatus == TripPublicationStatus.Published
            && existing.DestinationId == recommendation.DestinationId
            && existing.StartsOn <= request.Date
            && existing.EndsOn >= request.Date);
        var trip = await selectedTrip
            .AsSplitQuery()
            .Include(existing => existing.Destination)
            .Include(existing => existing.Reservations)
            .Include(existing => existing.Reservations).ThenInclude(item => item.TripDayBlock)
            .Include(existing => existing.DayPlans)
                .ThenInclude(day => day.Blocks)
            .SingleOrDefaultAsync(cancellationToken);

        if (trip is null) return new(false, unavailable, null);

        if (isTrial && !FreePlanningPolicy.CanPlanDate(trip.StartsOn, request.Date))
            return new(false, "Activa el pase para planear más de tres días y completar tu viaje.", null);

        if (!CanAccessRecommendation(user, recommendation))
        {
            return new SaveItineraryItemResponse(false, "Esa recomendacion no esta disponible para tu cuenta.", null);
        }

        if (request.ClientMutationId.HasValue)
        {
            var replayedReservation = trip.Reservations.FirstOrDefault(reservation =>
                reservation.ClientMutationId == request.ClientMutationId);
            if (replayedReservation is not null)
            {
                return AlreadySaved(replayedReservation, trip.PlanRevision);
            }
        }

        if (request.ExpectedRevision is { } expectedRevision && trip.PlanRevision != expectedRevision)
            return new(false, "El itinerario cambió mientras preparábamos la propuesta. Actualiza el día y genera otra.", null, trip.PlanRevision);

        var replaced = request.ReplaceReservationId.HasValue
            ? trip.Reservations.SingleOrDefault(item => item.Id == request.ReplaceReservationId.Value) : null;
        if (request.ReplaceReservationId.HasValue && (replaced is null
            || !ItineraryPlanningPolicy.CanReplace(replaced) || replaced.Date != request.Date
            || replaced.RecommendationId != request.ExpectedRecommendationId))
            return new(false, "El evento cambió o no se puede reemplazar. Actualiza el día e inténtalo de nuevo.", null);

        var existingReservation = trip.Reservations.FirstOrDefault(reservation =>
            reservation.RecommendationId == recommendation.Id
            || string.Equals(reservation.Title, recommendation.Title, StringComparison.OrdinalIgnoreCase));
        if (existingReservation is not null)
        {
            if (replaced is not null)
                return new(false, "La alternativa ya está en tu itinerario. El evento original se conserva.", null);
            return new SaveItineraryItemResponse(
                true,
                "Ese plan ya estaba guardado en tu itinerario.",
                ToDto(existingReservation),
                trip.PlanRevision);
        }

        var isFirstTravelerItem = !trip.Reservations.Any(item => item.Owner == ItineraryItemOwner.Traveler);
        var requestedPeriod = request.PeriodKey is null
            ? TripPlanPeriods.Resolve(request.StartsAt)
            : TripPlanPeriods.Find(request.PeriodKey);
        if (requestedPeriod is null)
            return new(false, "Momento del día inválido. Actualiza la propuesta.", null, trip.PlanRevision);
        var day = trip.DayPlans.FirstOrDefault(item => item.Date == request.Date);
        if (day is null && request.PeriodKey is not null && replaced is null)
        {
            day = new TripDayPlan
            {
                Id = Guid.NewGuid(), TripId = trip.Id, Trip = trip, Date = request.Date,
                DayNumber = request.Date.DayNumber - trip.StartsOn.DayNumber + 1,
                City = ResolveCity(recommendation, trip)
            };
            trip.DayPlans.Add(day);
        }
        var block = day?.Blocks.FirstOrDefault(item => item.PeriodKey == requestedPeriod.Key);
        if (block is null && day is not null && request.PeriodKey is not null && replaced is null)
        {
            block = new TripDayBlock
            {
                Id = Guid.NewGuid(), TripDayPlanId = day.Id, TripDayPlan = day,
                PeriodKey = requestedPeriod.Key, SortOrder = requestedPeriod.SortOrder
            };
            day.Blocks.Add(block);
        }
        TimeOnly? endsAt = request.TimePrecision == ItineraryTimePrecision.Exact
            ? request.EndsAt ?? request.StartsAt.AddMinutes(recommendation.SuggestedDurationMinutes)
            : null;
        var reservation = new Reservation
        {
            Id = replaced?.Id ?? Guid.NewGuid(),
            ClientMutationId = request.ClientMutationId,
            TripId = trip.Id,
            TripDayBlockId = block?.Id,
            TripDayBlock = block,
            Type = ReservationType.Event,
            PlanningKind = ScheduleItemKind.Recommendation,
            Owner = ItineraryItemOwner.Traveler,
            ItemSource = ItineraryItemSource.YukuRecommendation,
            TimePrecision = request.TimePrecision,
            Flexibility = ItineraryFlexibility.Flexible,
            DurationMinutes = recommendation.SuggestedDurationMinutes,
            Date = request.Date,
            StartsAt = request.PeriodKey is not null && request.TimePrecision == ItineraryTimePrecision.PeriodOnly
                ? requestedPeriod.StartsAt : request.StartsAt,
            EndsAt = endsAt,
            Title = recommendation.Title,
            City = ResolveCity(recommendation, trip),
            LocationName = recommendation.Title,
            Address = recommendation.Neighborhood,
            ConfirmationCode = "AI-PLAN",
            Notes = "Guardado desde Travel Assistant.",
            SourceName = "Travel Assistant"
        };

        reservation.CapturePlace(recommendation);
        if (replaced is null)
            dbContext.Reservations.Add(reservation);
        else
        {
            reservation.SortOrder = replaced.SortOrder;
            reservation.StartsAt = replaced.StartsAt;
            reservation.TimePrecision = replaced.TimePrecision;
            reservation.EndsAt = replaced.TimePrecision == ItineraryTimePrecision.Exact
                ? replaced.StartsAt.AddMinutes(recommendation.SuggestedDurationMinutes) : null;
            reservation.Notes = replaced.Notes;
            reservation.TimeZoneId = replaced.TimeZoneId;
            reservation.TripDayBlockId = replaced.TripDayBlockId;
            reservation.TripDayBlock = replaced.TripDayBlock;
            dbContext.Entry(replaced).CurrentValues.SetValues(reservation);
        }
        dbContext.RecommendationInteractionSignals.Add(CreateSavedSignal(user, trip.Id, recommendation.Id));
        trip.PlanRevision++;
        trip.UpdatedAtUtc = DateTimeOffset.UtcNow;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException) when (request.ClientMutationId.HasValue)
        {
            if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
            // A retry may race the original request. The unique database index is the
            // authority; reload the first committed result instead of creating a duplicate.
            dbContext.ChangeTracker.Clear();
            var committedReservation = await selectedTrip
                .AsNoTracking()
                .SelectMany(existing => existing.Reservations)
                .Include(existing => existing.Trip)
                .FirstOrDefaultAsync(existing =>
                    existing.TripId == trip.Id
                    && existing.ClientMutationId == request.ClientMutationId,
                    cancellationToken);
            if (committedReservation is not null)
            {
                return AlreadySaved(committedReservation, committedReservation.Trip?.PlanRevision);
            }

            throw;
        }

        if (isFirstTravelerItem && analytics is not null)
            await analytics.RecordServerEventAsync(user.Id, trip.Id, "first_item_saved", "assistant", null, cancellationToken);

        return new SaveItineraryItemResponse(
            true,
            "Plan guardado en tu itinerario.",
            ToDto(reservation),
            trip.PlanRevision);
    }

    private static SaveItineraryItemResponse AlreadySaved(Reservation reservation, int? revision) =>
        new(true, "Ese plan ya estaba guardado en tu itinerario.", ToDto(reservation), revision);

    private static bool CanAccessRecommendation(AppUser user, Recommendation recommendation)
    {
        var now = DateTimeOffset.UtcNow;
        var activeEntitlements = user.Entitlements
            .Where(entitlement => entitlement.ExpiresAt is null || entitlement.ExpiresAt > now)
            .ToList();

        var entitlements = UserEntitlementProjection.Map(user, activeEntitlements);

        return ContentAccessPolicy.IsRecommendationUnlocked(
            entitlements,
            recommendation.AccessLevel,
            recommendation.DestinationId,
            recommendation.Packages.Select(package => package.Id).ToList());
    }

    private static string ResolveCity(Recommendation recommendation, Trip trip)
    {
        var neighborhoodParts = recommendation.Neighborhood
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return neighborhoodParts.LastOrDefault(part => !string.IsNullOrWhiteSpace(part))
            ?? trip.Destination?.Name
            ?? "Destino";
    }

    private static ScheduleItemDto ToDto(Reservation reservation) => TravelerItineraryService.ToDto(reservation);

    private static RecommendationInteractionSignal CreateSavedSignal(
        AppUser user,
        Guid tripId,
        Guid recommendationId) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TripId = tripId,
            RecommendationId = recommendationId,
            Signal = RecommendationSignal.Saved,
            Source = "assistant_save_itinerary",
            OccurredAtUtc = DateTimeOffset.UtcNow,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
}
