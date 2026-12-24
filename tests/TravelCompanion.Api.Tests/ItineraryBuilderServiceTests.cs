using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed class ItineraryBuilderServiceTests
{
    [Theory]
    [InlineData(SessionAccessMode.Trip)]
    [InlineData(SessionAccessMode.FreeMapPreview)]
    public async Task Read_only_profiles_cannot_create_itinerary_items(SessionAccessMode accessMode)
    {
        await using var dbContext = CreateDbContext();
        var destination = CreateDestination();
        var user = CreateUser();
        var startsOn = new DateOnly(2026, 10, 1);
        var trip = new Trip
        {
            Id = Guid.NewGuid(), AppUserId = user.Id, DestinationId = destination.Id,
            TravelerName = user.DisplayName, StartsOn = startsOn, EndsOn = startsOn.AddDays(1),
            ExperienceMode = ExperienceMode.CuratedPremium, PublicationStatus = TripPublicationStatus.Published
        };
        dbContext.AddRange(destination, user, trip);
        await dbContext.SaveChangesAsync();
        var sessionService = new UserSessionService(dbContext);
        var (_, token) = await sessionService.CreateSessionAsync(user, tripId: trip.Id, accessMode: accessMode);
        var service = new TravelerItineraryService(dbContext, new TravelerAccessService(sessionService));
        var request = new ItineraryItemMutationRequest(
            null, null, "Intento", startsOn, "morning", false, null, null,
            "Tokyo", "Intento", "Tokyo, Japan", null, null, null, 0, "readonly-test");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.CreateAsync(CreateHttpContext(token), request));
        Assert.Empty(await dbContext.Reservations.ToListAsync());
    }

    [Fact]
    public async Task Builder_setup_creates_blank_blocks_and_traveler_can_add_yuku_item()
    {
        await using var dbContext = CreateDbContext();
        var destination = CreateDestination();
        var user = CreateUser();
        var grant = new BuilderAccessGrant
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            AppUser = user,
            DestinationId = destination.Id,
            Destination = destination,
            PinHash = "test"
        };
        dbContext.AddRange(destination, user, grant);
        await dbContext.SaveChangesAsync();

        var sessionService = new UserSessionService(dbContext);
        var (_, token) = await sessionService.CreateSessionAsync(user, accessMode: SessionAccessMode.Builder);
        var httpContext = CreateHttpContext(token);
        var setupService = new BuilderTripService(dbContext, sessionService);
        var startsOn = new DateOnly(2026, 10, 1);
        var setup = await setupService.SaveAsync(httpContext, new SaveBuilderTripSetupRequest(
            startsOn,
            startsOn.AddDays(2),
            "Asia/Tokyo",
            0,
            [new BuilderTripSetupSegmentDto("Tokyo", startsOn, startsOn.AddDays(2), "Hotel Test")]),
            CancellationToken.None);

        Assert.True(setup.IsConfigured);
        var trip = await dbContext.Trips.Include(item => item.DayPlans).ThenInclude(day => day.Blocks).SingleAsync();
        Assert.Equal(ExperienceMode.SelfServiceBuilder, trip.ExperienceMode);
        Assert.Equal(3, trip.DayPlans.Count);
        Assert.All(trip.DayPlans, day =>
        {
            Assert.Equal(4, day.Blocks.Count);
            Assert.All(day.Blocks, block => Assert.False(block.AutofillEnabled));
        });

        var recommendation = new Recommendation
        {
            Id = Guid.NewGuid(),
            DestinationId = destination.Id,
            Title = "Test cafe",
            Category = "Food",
            Neighborhood = "Tokyo, Japan",
            Description = "Test",
            Tags = ["cafe"],
            PriceLevel = "low",
            Latitude = 35.6m,
            Longitude = 139.7m,
            SuggestedDurationMinutes = 45,
            AccessLevel = ContentAccessLevel.Free
        };
        dbContext.Recommendations.Add(recommendation);
        await dbContext.SaveChangesAsync();

        var accessService = new TravelerAccessService(sessionService);
        var itineraryService = new TravelerItineraryService(dbContext, accessService);
        var result = await itineraryService.CreateAsync(httpContext, new ItineraryItemMutationRequest(
            recommendation.Id, null, recommendation.Title, startsOn, "morning", false, null, null,
            "Tokyo", recommendation.Title, recommendation.Neighborhood, null,
            recommendation.Latitude, recommendation.Longitude, setup.Revision, "test-create"));

        Assert.True(result.Success);
        Assert.Equal(ItineraryFlexibility.FixedByTraveler, result.Item!.Flexibility);
        Assert.Equal(ItineraryItemOwner.Traveler, result.Item?.Owner);
        Assert.Equal(ItineraryItemSource.YukuRecommendation, result.Item?.ItemSource);
        Assert.Equal(ItineraryTimePrecision.PeriodOnly, result.Item?.TimePrecision);
        Assert.Equal(recommendation.Id, result.Item?.RecommendationId);
        var timed = new ItineraryItemMutationRequest(recommendation.Id, null, recommendation.Title, startsOn,
            "night", true, new TimeOnly(15, 0), null, "Tokyo", recommendation.Title, "", null,
            null, null, result.Revision, "test-edit", true);
        var updated = await itineraryService.UpdateAsync(httpContext, result.Item!.Id, timed);
        Assert.Equal(ScheduleItemKind.Recommendation, updated.Item!.PlanningKind);
        Assert.Equal(ItineraryFlexibility.FixedByTraveler, updated.Item.Flexibility);
        Assert.Equal(new TimeOnly(15, 0), updated.Item.StartsAt);
        Assert.Equal("night", updated.Item.PeriodKey);
        Assert.True(updated.Item.UsesFullCard);
        var today = await new TodayRecommendationService(dbContext, NullLogger<TodayRecommendationService>.Instance)
            .GetTodayAsync(user, setup.TripId, startsOn, null, CancellationToken.None);
        var night = Assert.Single(today!.Sections, section => section.PeriodKey == "night");
        var timedCard = Assert.Single(night.Reservations);
        Assert.Equal(updated.Item.Id, timedCard.Id);
        Assert.Equal("Test", timedCard.CuratedNotes);
        Assert.Empty(night.Recommendations);
        Assert.DoesNotContain(today.Sections.Where(section => section.PeriodKey != "night").SelectMany(section => section.Reservations), card => card.Id == timedCard.Id);
        var persisted = await dbContext.Reservations.SingleAsync(item => item.RecommendationId == recommendation.Id);
        Assert.Equal("night", trip.DayPlans.SelectMany(d => d.Blocks).Single(b => b.Id == persisted.TripDayBlockId).PeriodKey);
        Assert.Equal(recommendation.Latitude, persisted.Latitude);
        var reloaded = await setupService.GetAsync(httpContext);
        var reloadedCard = Assert.Single(reloaded!.Schedule!.Items, item => item.RecommendationId == recommendation.Id);
        Assert.Equal("night", reloadedCard.PeriodKey);
        Assert.Equal(new TimeOnly(15, 0), reloadedCard.StartsAt);
        Assert.Equal("Test", reloadedCard.CuratedNotes);
        var untimed = await itineraryService.UpdateAsync(httpContext, result.Item.Id,
            timed with { UseExactTime = false, StartsAt = null, ExpectedRevision = updated.Revision });
        Assert.Equal(ScheduleItemKind.Recommendation, untimed.Item!.PlanningKind);
        var booked = await itineraryService.UpdateAsync(httpContext, result.Item.Id,
            timed with { ExpectedRevision = untimed.Revision, IsPersonalReservation = true });
        Assert.True(booked.Item!.IsConfirmedReservation);
        Assert.Equal(recommendation.Id, booked.Item.RecommendationId);
        var restored = await itineraryService.UpdateAsync(httpContext, result.Item.Id,
            timed with { ExpectedRevision = booked.Revision, IsPersonalReservation = false, UseExactTime = false, StartsAt = null });
        Assert.Equal(ScheduleItemKind.Recommendation, restored.Item!.PlanningKind);
        Assert.Equal(recommendation.Id, restored.Item.RecommendationId);
        Assert.Equal(restored.Item.Id, (await dbContext.Reservations.SingleAsync(item => item.RecommendationId == recommendation.Id)).Id);
        var revision = restored.Revision;
        foreach (var exact in new[] { false, true })
        {
            var manual = await itineraryService.CreateAsync(httpContext, timed with
            {
                RecommendationId = null, Title = "Manual without duration",
                UseExactTime = exact, StartsAt = exact ? new TimeOnly(11, 0) : null,
                EndsAt = null, DurationMinutes = null, ExpectedRevision = revision,
                IdempotencyKey = $"manual-no-duration-{exact}"
            });
            Assert.True(manual.Success);
            var saved = await dbContext.Reservations.SingleAsync(r => r.Id == manual.Item!.Id);
            Assert.Null(saved.DurationMinutes);
            Assert.Null(saved.EndsAt);
            revision = manual.Revision;
        }

    }

    [Fact]
    public async Task Google_place_keeps_location_appears_in_insights_and_retry_does_not_duplicate()
    {
        await using var dbContext = CreateDbContext();
        var destination = CreateDestination();
        var user = CreateUser();
        dbContext.AddRange(destination, user, new BuilderAccessGrant
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            AppUser = user,
            DestinationId = destination.Id,
            Destination = destination,
            PinHash = "test"
        });
        await dbContext.SaveChangesAsync();

        var sessionService = new UserSessionService(dbContext);
        var (_, token) = await sessionService.CreateSessionAsync(user, accessMode: SessionAccessMode.Builder);
        var httpContext = CreateHttpContext(token);
        var startsOn = new DateOnly(2026, 9, 18);
        var setup = await new BuilderTripService(dbContext, sessionService).SaveAsync(
            httpContext,
            new SaveBuilderTripSetupRequest(
                startsOn,
                startsOn.AddDays(1),
                "Asia/Tokyo",
                0,
                [new BuilderTripSetupSegmentDto("Kyoto", startsOn, startsOn.AddDays(1))]));
        var service = new TravelerItineraryService(dbContext, new TravelerAccessService(sessionService));
        var request = new ItineraryItemMutationRequest(
            null,
            "google-place-1",
            "Tonkatsu Suzuki",
            startsOn,
            "afternoon",
            false,
            null,
            null,
            null,
            "Tonkatsu Suzuki",
            "123 Example, Osaka, Japan",
            null,
            35.0116m,
            135.7681m,
            setup.Revision,
            "google-place-create");

        var created = await service.CreateAsync(httpContext, request);
        var retried = await service.CreateAsync(httpContext, request);

        Assert.Equal(created.Item!.Id, retried.Item!.Id);
        Assert.Equal(created.Revision, retried.Revision);
        // A reopened editor has the latest setup revision, but the original POST key.
        var reopened = await service.CreateAsync(httpContext, request with { ExpectedRevision = created.Revision });
        Assert.True(reopened.Success);
        Assert.False(reopened.HasOverlap);
        Assert.Equal(created.Item.Id, reopened.Item!.Id);
        Assert.Equal(setup.Revision + 1, reopened.Revision);
        var item = await dbContext.Reservations.SingleAsync(candidate => candidate.ProviderPlaceId == "google-place-1");
        Assert.Equal(ItineraryItemSource.GooglePlace, item.ItemSource);
        Assert.Equal("Kyoto", item.City);
        Assert.Equal("123 Example, Osaka, Japan", item.Address);
        Assert.Equal(35.0116m, item.Latitude);
        Assert.Equal(135.7681m, item.Longitude);

        var today = await new TodayRecommendationService(
                dbContext,
                NullLogger<TodayRecommendationService>.Instance)
            .GetTodayAsync(user, setup.TripId, startsOn, null, CancellationToken.None);
        var afternoon = Assert.Single(today!.Sections, section => section.PeriodKey == "afternoon");
        var visibleItem = Assert.Single(afternoon.Reservations, candidate => candidate.Id == item.Id);
        Assert.Equal(ItineraryItemSource.GooglePlace, visibleItem.ItemSource);

        var editor = await new TripPlanEditorService(
                dbContext,
                new PasswordHasher<Trip>(),
                NullLogger<TripPlanEditorService>.Instance)
            .GetEditorAsync(setup.TripId!.Value);
        var afternoonDraft = Assert.Single(
            editor!.Payload.Days.Single(day => day.Date == startsOn).Blocks,
            block => block.PeriodKey == "afternoon");
        Assert.Contains(afternoonDraft.Items, candidate => candidate.Id == item.Id);

        var insight = Assert.Single((await new ExternalPlaceInsightsService(dbContext).GetReportAsync()).Places);
        Assert.Equal("Kyoto", insight.City);
        Assert.Equal(1, insight.SavedCount);

        var preserved = await service.UpdateAsync(httpContext, item.Id, request with
        {
            Title = "Tonkatsu Suzuki editado",
            Latitude = null,
            Longitude = null,
            ExpectedRevision = created.Revision
        });
        var preservedItem = await dbContext.Reservations.SingleAsync(candidate => candidate.Id == item.Id);
        Assert.Equal(35.0116m, preservedItem.Latitude);
        Assert.Equal(135.7681m, preservedItem.Longitude);

        // The editor must round-trip location metadata when only the start time changes.
        var timed = await service.UpdateAsync(httpContext, item.Id, request with
        {
            UseExactTime = true, StartsAt = new TimeOnly(13, 48), EndsAt = new TimeOnly(14, 48),
            TimeZoneId = "Europe/Madrid",
            Latitude = preserved.Item!.Latitude, Longitude = preserved.Item.Longitude,
            GooglePlaceId = preserved.Item.ProviderPlaceId,
            ExpectedRevision = preserved.Revision
        });
        Assert.Equal(new TimeOnly(13, 48), timed.Item!.StartsAt);
        Assert.Equal("Europe/Madrid", timed.Item.TimeZoneId);
        Assert.Equal(preserved.Item.ProviderPlaceId, timed.Item.ProviderPlaceId);
        Assert.Equal(preserved.Item.Latitude, timed.Item.Latitude);
        Assert.Equal(preserved.Item.Longitude, timed.Item.Longitude);
        Assert.Equal(preserved.Item.Address, timed.Item.Address);
        Assert.Equal(preserved.Item.LocationName, timed.Item.LocationName);
        Assert.Equal(preserved.Item.Notes, timed.Item.Notes);

        var updated = await service.UpdateAsync(httpContext, item.Id, request with
        {
            GooglePlaceId = null,
            Title = "Plan libre",
            LocationName = "Mi lugar favorito",
            Address = "Dirección escrita a mano",
            Latitude = null,
            Longitude = null,
            ExpectedRevision = timed.Revision
        });

        Assert.Equal(ItineraryItemSource.Manual, updated.Item!.ItemSource);
        Assert.Null(updated.Item.ProviderPlaceId);
        Assert.Empty((await new ExternalPlaceInsightsService(dbContext).GetReportAsync()).Places);
        var coordinateRequest = request with
        {
            GooglePlaceId = null, ExpectedRevision = updated.Revision,
            UseExactTime = true, StartsAt = new TimeOnly(13, 0), Notes = "Keep my notes",
            Latitude = 35.0116m, Longitude = 135.7681m
        };
        var coordinateOnly = await service.UpdateAsync(httpContext, item.Id, coordinateRequest);
        var rescheduled = await service.UpdateAsync(httpContext, item.Id, coordinateRequest with
        {
            StartsAt = new TimeOnly(14, 0), ExpectedRevision = coordinateOnly.Revision,
            Latitude = coordinateOnly.Item!.Latitude, Longitude = coordinateOnly.Item.Longitude
        });
        Assert.Null(rescheduled.Item!.ProviderPlaceId);
        Assert.Equal(35.0116m, rescheduled.Item.Latitude);
        Assert.Equal(135.7681m, rescheduled.Item.Longitude);
        Assert.Equal("Keep my notes", rescheduled.Item.Notes);
        var localRequest = coordinateRequest with
        {
            StartsAt = new TimeOnly(15, 0), ExpectedRevision = rescheduled.Revision,
            TimeZoneId = "Europe/Madrid", IdempotencyKey = "phone-local-create"
        };
        var localCreated = await service.CreateAsync(httpContext, localRequest);
        Assert.Equal("Europe/Madrid", localCreated.Item!.TimeZoneId);
        Assert.Equal(new TimeOnly(15, 0), localCreated.Item.StartsAt);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(httpContext, localRequest with
        {
            StartsAt = new TimeOnly(16, 0), TimeZoneId = "Invalid/Zone",
            ExpectedRevision = localCreated.Revision, IdempotencyKey = "bad-time-zone"
        }));
    }

    [Fact]
    public async Task Builder_can_delete_manual_trip_without_losing_access_or_leaving_linked_data()
    {
        await using var dbContext = CreateDbContext();
        var destination = CreateDestination();
        var user = CreateUser();
        var grant = new BuilderAccessGrant
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            AppUser = user,
            DestinationId = destination.Id,
            Destination = destination,
            PinHash = "test"
        };
        dbContext.AddRange(destination, user, grant);
        await dbContext.SaveChangesAsync();

        var sessionService = new UserSessionService(dbContext);
        var (_, token) = await sessionService.CreateSessionAsync(user, accessMode: SessionAccessMode.Builder);
        var httpContext = CreateHttpContext(token);
        var service = new BuilderTripService(dbContext, sessionService);
        var startsOn = new DateOnly(2026, 10, 1);
        var setup = await service.SaveAsync(httpContext, new SaveBuilderTripSetupRequest(
            startsOn,
            startsOn.AddDays(2),
            "Asia/Tokyo",
            0,
            [new BuilderTripSetupSegmentDto("Tokyo", startsOn, startsOn.AddDays(2), "Hotel Test")]),
            CancellationToken.None);
        var tripId = setup.TripId!.Value;
        var reservation = new Reservation
        {
            Id = Guid.NewGuid(), TripId = tripId, Date = startsOn, StartsAt = new TimeOnly(9, 0),
            Title = "Plan de prueba", City = "Tokyo", LocationName = "Test", Address = string.Empty,
            ConfirmationCode = string.Empty, Notes = string.Empty, Owner = ItineraryItemOwner.Traveler
        };
        dbContext.Reservations.Add(reservation);
        dbContext.NotificationOutboxItems.Add(new NotificationOutboxItem
        {
            Id = Guid.NewGuid(), UserId = user.Id, ReservationId = reservation.Id,
            DeduplicationKey = $"delete-test-{reservation.Id}", Kind = "schedule-reminder",
            Title = "Recordatorio", Body = "Prueba", ScheduledForUtc = DateTimeOffset.UtcNow.AddHours(1)
        });
        await sessionService.CreateSessionAsync(user, tripId: tripId, accessMode: SessionAccessMode.Builder);
        await dbContext.SaveChangesAsync();

        var conflict = await Assert.ThrowsAsync<BuilderRevisionConflictException>(() => service.DeleteAsync(
            httpContext,
            new DeleteBuilderTripSetupRequest(tripId, setup.Revision - 1),
            CancellationToken.None));
        Assert.Equal(setup.Revision, conflict.CurrentRevision);

        var deleted = await service.DeleteAsync(
            httpContext,
            new DeleteBuilderTripSetupRequest(tripId, setup.Revision),
            CancellationToken.None);

        Assert.False(deleted.IsConfigured);
        Assert.Null(deleted.TripId);
        Assert.Empty(await dbContext.Trips.ToListAsync());
        Assert.Empty(await dbContext.Reservations.ToListAsync());
        Assert.Empty(await dbContext.NotificationOutboxItems.ToListAsync());
        Assert.All(await dbContext.AppUserSessions.Where(item => item.UserId == user.Id).ToListAsync(), item => Assert.Null(item.TripId));
        var preservedGrant = await dbContext.BuilderAccessGrants.SingleAsync();
        Assert.Null(preservedGrant.TripId);
        Assert.Equal(BuilderAccessStatus.Active, preservedGrant.Status);
    }

    [Fact]
    public async Task Builder_persists_selected_google_hotel_metadata_for_today()
    {
        await using var dbContext = CreateDbContext();
        var destination = CreateDestination();
        var user = CreateUser();
        dbContext.AddRange(destination, user, new BuilderAccessGrant
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            AppUser = user,
            DestinationId = destination.Id,
            Destination = destination,
            PinHash = "test"
        });
        await dbContext.SaveChangesAsync();

        var sessionService = new UserSessionService(dbContext);
        var (_, token) = await sessionService.CreateSessionAsync(user, accessMode: SessionAccessMode.Builder);
        var startsOn = new DateOnly(2026, 10, 1);
        var service = new BuilderTripService(dbContext, sessionService);
        var setup = await service.SaveAsync(
            CreateHttpContext(token),
            new SaveBuilderTripSetupRequest(
                startsOn,
                startsOn.AddDays(1),
                "Asia/Tokyo",
                0,
                [new BuilderTripSetupSegmentDto(
                    "Kyoto",
                    startsOn,
                    startsOn.AddDays(1),
                    "Hotel Kyoto",
                    "Kyoto, Japan",
                    35.0116m,
                    135.7681m,
                    "hotel-kyoto-1")]));

        var segment = Assert.Single(setup.Segments);
        Assert.Equal("Hotel Kyoto", segment.HotelName);
        Assert.Equal("Kyoto, Japan", segment.HotelAddress);
        Assert.Equal(35.0116m, segment.HotelLatitude);
        Assert.Equal(135.7681m, segment.HotelLongitude);
        Assert.All(
            await dbContext.TripDayPlans.Where(day => day.TripId == setup.TripId).ToListAsync(),
            day =>
            {
                Assert.Equal("Hotel Kyoto", day.HotelBase);
                Assert.Equal("Kyoto, Japan", day.BaseAddress);
                Assert.Equal("hotel-kyoto-1", day.BaseProviderPlaceId);
            });
    }

    [Fact]
    public async Task Builder_delete_rejects_curated_trip_even_when_grant_points_to_it()
    {
        await using var dbContext = CreateDbContext();
        var destination = CreateDestination();
        var user = CreateUser();
        var trip = new Trip
        {
            Id = Guid.NewGuid(), AppUserId = user.Id, DestinationId = destination.Id,
            TravelerName = user.DisplayName, StartsOn = new DateOnly(2026, 10, 1),
            EndsOn = new DateOnly(2026, 10, 3), ExperienceMode = ExperienceMode.CuratedPremium,
            PublicationStatus = TripPublicationStatus.Published
        };
        var grant = new BuilderAccessGrant
        {
            Id = Guid.NewGuid(), AppUserId = user.Id, AppUser = user,
            DestinationId = destination.Id, Destination = destination,
            TripId = trip.Id, Trip = trip, PinHash = "test"
        };
        dbContext.AddRange(destination, user, trip, grant);
        await dbContext.SaveChangesAsync();
        var sessionService = new UserSessionService(dbContext);
        var (_, token) = await sessionService.CreateSessionAsync(
            user,
            tripId: trip.Id,
            accessMode: SessionAccessMode.Builder);
        var service = new BuilderTripService(dbContext, sessionService);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.DeleteAsync(
            CreateHttpContext(token),
            new DeleteBuilderTripSetupRequest(trip.Id, trip.PlanRevision),
            CancellationToken.None));
        Assert.True(await dbContext.Trips.AnyAsync(item => item.Id == trip.Id));
    }

    [Fact]
    public async Task Builder_edit_preserves_plans_and_reports_dates_excluded_by_new_range()
    {
        await using var dbContext = CreateDbContext();
        var destination = CreateDestination();
        var user = CreateUser();
        var grant = new BuilderAccessGrant
        {
            Id = Guid.NewGuid(), AppUserId = user.Id, AppUser = user,
            DestinationId = destination.Id, Destination = destination, PinHash = "test"
        };
        dbContext.AddRange(destination, user, grant);
        await dbContext.SaveChangesAsync();
        var sessionService = new UserSessionService(dbContext);
        var (_, token) = await sessionService.CreateSessionAsync(user, accessMode: SessionAccessMode.Builder);
        var context = CreateHttpContext(token);
        var service = new BuilderTripService(dbContext, sessionService);
        var startsOn = new DateOnly(2026, 10, 1);
        var setup = await service.SaveAsync(context, new SaveBuilderTripSetupRequest(
            startsOn, startsOn.AddDays(2), "Asia/Tokyo", 0,
            [new BuilderTripSetupSegmentDto("Tokyo", startsOn, startsOn.AddDays(2))]));
        var reservation = new Reservation
        {
            Id = Guid.NewGuid(), TripId = setup.TripId!.Value, Date = startsOn.AddDays(2), StartsAt = new TimeOnly(18, 0),
            Title = "Cena", City = "Tokyo", LocationName = "Cena", Address = string.Empty,
            ConfirmationCode = string.Empty, Notes = string.Empty, Owner = ItineraryItemOwner.Traveler
        };
        dbContext.Reservations.Add(reservation);
        await dbContext.SaveChangesAsync();

        var exclusion = await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(context,
            new SaveBuilderTripSetupRequest(startsOn, startsOn.AddDays(1), "Asia/Tokyo", setup.Revision,
                [new BuilderTripSetupSegmentDto("Tokyo", startsOn, startsOn.AddDays(1))])));
        Assert.Contains("03/10/2026", exclusion.Message);

        var edited = await service.SaveAsync(context, new SaveBuilderTripSetupRequest(
            startsOn, startsOn.AddDays(2), "Asia/Tokyo", setup.Revision,
            [new BuilderTripSetupSegmentDto("Kyoto", startsOn, startsOn.AddDays(2), "Hotel Kyoto")]),
            CancellationToken.None);
        Assert.Equal(setup.Revision + 1, edited.Revision);
        Assert.True(await dbContext.Reservations.AnyAsync(item => item.Id == reservation.Id));
        Assert.All(edited.Segments, item => Assert.Equal("Kyoto", item.City));
    }

    [Fact]
    public async Task Personal_booking_retries_reloads_edits_and_unmarks_the_same_event()
    {
        await using var db = CreateDbContext();
        var destination = CreateDestination();
        var user = CreateUser();
        db.AddRange(destination, user, new BuilderAccessGrant { Id = Guid.NewGuid(), AppUserId = user.Id,
            AppUser = user, DestinationId = destination.Id, Destination = destination, PinHash = "test" });
        await db.SaveChangesAsync();
        var sessions = new UserSessionService(db);
        var (_, token) = await sessions.CreateSessionAsync(user, accessMode: SessionAccessMode.Builder);
        var context = CreateHttpContext(token);
        var builder = new BuilderTripService(db, sessions);
        var service = new TravelerItineraryService(db, new TravelerAccessService(sessions));
        var date = new DateOnly(2027, 5, 10);
        var setup = await builder.SaveAsync(context,
            new(date, date.AddDays(1), "Asia/Tokyo", 0, [new("Tokyo", date, date.AddDays(1))]));
        var request = new ItineraryItemMutationRequest(null, null, "Cena", date, "night", true, new(20, 0), null,
            "Tokyo", "Cena", "", "Nota", null, null, setup.Revision, "personal-booking",
            IsPersonalReservation: true, ConfirmationCode: " TEST-1 ") { ExpectedTripId = setup.TripId };
        foreach (var invalid in new[] { " AI-plan ", "A\nB", new string('A', 81) })
            await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(context, request with { ConfirmationCode = invalid }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(context, request with { IsPersonalReservation = false }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(context, request with { UseExactTime = false, StartsAt = null }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(context, request with
            { Date = default, IsPersonalReservation = false, ConfirmationCode = null }));
        Assert.False(await db.Reservations.AnyAsync());

        var saved = await service.CreateAsync(context, request);
        var retry = await service.CreateAsync(context, request);
        Assert.Equal(saved.Item!.Id, retry.Item!.Id);
        Assert.False((await service.CreateAsync(context, request with { ConfirmationCode = "OTHER" })).Success);
        db.ChangeTracker.Clear();
        var item = Assert.Single((await builder.GetAsync(context))!.Schedule!.Items);
        Assert.Equal(saved.Item.Id, item.Id);
        Assert.Equal("TEST-1", item.ConfirmationCode);
        Assert.True(item.IsConfirmedReservation && item.CanEditPersonalEvent && item.IsProtected);
        Assert.False(item.CanAdapt);
        var move = request with { ExpectedRevision = saved.Revision, StartsAt = new(21, 0),
            IsPersonalReservation = null, ConfirmationCode = null };
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAsync(context, item.Id, move with
            { UseExactTime = false, StartsAt = null }));
        var moved = await service.UpdateAsync(context, item.Id, move);
        Assert.Equal("TEST-1", moved.Item!.ConfirmationCode);
        Assert.Equal(new TimeOnly(21, 0), moved.Item.StartsAt);
        var edit = await service.UpdateAsync(context, item.Id, move with { ExpectedRevision = moved.Revision,
            IsPersonalReservation = true, ConfirmationCode = "TEST-2" });
        Assert.Equal("TEST-2", edit.Item!.ConfirmationCode);
        await Assert.ThrowsAsync<BuilderRevisionConflictException>(() => service.UpdateAsync(context, item.Id, move));
        var unmarked = await service.UpdateAsync(context, item.Id,
            move with { ExpectedRevision = edit.Revision, IsPersonalReservation = false });
        Assert.False(unmarked.Item!.IsConfirmedReservation);
        Assert.Equal(ScheduleItemKind.ManualEvent, unmarked.Item.PlanningKind);
        Assert.Equal(ItineraryFlexibility.FixedByTraveler, unmarked.Item.Flexibility);
        Assert.Empty(unmarked.Item.ConfirmationCode);
        Assert.Equal(item.Id, (await db.Reservations.SingleAsync()).Id);
        Assert.Equal("Nota", unmarked.Item.Notes);

        var flexible = move with { UseExactTime = false, StartsAt = null, ExpectedRevision = unmarked.Revision,
            IdempotencyKey = "first-flexible", PeriodKey = "afternoon" };
        var one = await service.CreateAsync(context, flexible);
        var two = await service.CreateAsync(context, flexible with { IdempotencyKey = "second-flexible", ExpectedRevision = one.Revision });
        var exact = await service.CreateAsync(context, request with { IdempotencyKey = "afternoon-reservation",
            PeriodKey = "afternoon", StartsAt = new(16, 0), ExpectedRevision = two.Revision });
        Assert.True(one.Success && two.Success && exact.Success);
        Assert.False(one.Item!.HasExactTime || two.Item!.HasExactTime);
        Assert.True(exact.Item!.IsConfirmedReservation && exact.Item.HasExactTime);
        var overlap = await service.CreateAsync(context, request with { IdempotencyKey = "real-overlap",
            PeriodKey = "afternoon", StartsAt = new(16, 0), ExpectedRevision = exact.Revision });
        Assert.True(overlap.HasOverlap);
    }

    [Fact]
    public async Task Calendar_reimport_keeps_original_event_and_identity_is_scoped_to_owner_and_trip()
    {
        await using var db = CreateDbContext();
        var destination = CreateDestination();
        db.Destinations.Add(destination);
        var sessions = new UserSessionService(db);
        var itinerary = new TravelerItineraryService(db, new TravelerAccessService(sessions));
        var date = new DateOnly(2026, 10, 8);
        var preview = CalendarExchange.Parse("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nUID:shared-calendar-id@example.test\r\nSUMMARY:Original\r\nDTSTART;TZID=Asia/Tokyo:20261008T233000\r\nDTEND;TZID=Asia/Tokyo:20261009T013000\r\nEND:VEVENT\r\nEND:VCALENDAR", "Asia/Tokyo", date, date.AddDays(1));
        var item = Assert.Single(preview.Events);
        var ids = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            var user = CreateUser(); user.Email = $"calendar-{i}@example.test";
            var grant = new BuilderAccessGrant { Id = Guid.NewGuid(), AppUserId = user.Id, AppUser = user,
                DestinationId = destination.Id, Destination = destination, PinHash = "test" };
            db.AddRange(user, grant); await db.SaveChangesAsync();
            var (_, token) = await sessions.CreateSessionAsync(user, accessMode: SessionAccessMode.Builder);
            var context = CreateHttpContext(token);
            var setup = await new BuilderTripService(db, sessions).SaveAsync(context,
                new(date, date.AddDays(1), "Asia/Tokyo", 0, [new("Tokyo", date, date.AddDays(1))]));
            var request = CalendarExchange.Mutation(item, setup.Revision);
            var saved = await itinerary.CreateAsync(context, request);
            var lostResponseRetry = await itinerary.CreateAsync(context, request);
            var changedImport = await itinerary.CreateAsync(context, request with { Title = "Changed in calendar", Date = date.AddDays(1) });
            Assert.True(saved.Success); Assert.Equal(saved.Item!.Id, lostResponseRetry.Item!.Id);
            Assert.Equal(saved.Item.Id, changedImport.Item!.Id); Assert.Equal("Original", changedImport.Item.Title);
            Assert.Equal(120, saved.Item.DurationMinutes); Assert.Equal(new TimeOnly(1, 30), saved.Item.EndsAt);
            Assert.Equal("Asia/Tokyo", saved.Item.TimeZoneId);
            ids.Add(saved.Item.Id);
            var (_, readOnlyToken) = await sessions.CreateSessionAsync(user, tripId: setup.TripId, accessMode: SessionAccessMode.BuilderReadOnly);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => itinerary.CreateAsync(CreateHttpContext(readOnlyToken), request));
        }
        Assert.Equal(2, ids.Distinct().Count()); Assert.Equal(2, await db.Reservations.CountAsync());
    }

    private static TravelCompanionDbContext CreateDbContext() => new(
        new DbContextOptionsBuilder<TravelCompanionDbContext>()
            .UseInMemoryDatabase($"builder-{Guid.NewGuid():N}")
            .Options);

    private static DefaultHttpContext CreateHttpContext(string token)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = $"Bearer {token}";
        return context;
    }

    private static AppUser CreateUser() => new()
    {
        Id = Guid.NewGuid(),
        Email = "builder@test.local",
        DisplayName = "Builder Test",
        MustChangePassword = false
    };

    private static Destination CreateDestination() => new()
    {
        Id = Guid.NewGuid(),
        Name = "Japon",
        Slug = "japon",
        Country = "Japan",
        TimeZoneId = "Asia/Tokyo",
        HeroImageUrl = string.Empty,
        ShortDescription = string.Empty
    };
}
