using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class TravelChatServiceTests
{
    [Fact]
    public async Task CreatePlanAsync_returns_structured_cards_from_user_reservations()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10),
            Reservations =
            [
                CreateReservation("Museum", new TimeOnly(9, 0), "Tokyo"),
                CreateReservation("Dinner", new TimeOnly(18, 0), "Tokyo")
            ]
        });
        dbContext.Recommendations.Add(new Recommendation
        {
            Id = Guid.NewGuid(),
            DestinationId = destinationId,
            Title = "Tsukiji Snack Walk",
            Category = "Food",
            Neighborhood = "Chuo, Tokyo",
            Description = "Local snacks in Tokyo before dinner.",
            Latitude = 35.665486m,
            Longitude = 139.770667m,
            SuggestedDurationMinutes = 90,
            AccessLevel = ContentAccessLevel.Free
        });
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "Proponeme un plan entre mis reservas de hoy",
                null,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                new GeoPointDto(35.665000m, 139.770000m),
                "es-ES"),
            CancellationToken.None);

        Assert.Equal("plan_between_reservations", response.Intent);
        Assert.Null(response.MissingContext);
        Assert.NotEmpty(response.ConversationId);
        Assert.Single(response.Cards);
        Assert.Equal("Tsukiji Snack Walk", response.Cards[0].Title);
        Assert.NotEmpty(response.Cards[0].WhyItFits);
        Assert.NotEmpty(response.SuggestedReplies);
    }

    [Theory]
    [InlineData("dime un plan")]
    [InlineData("quiero un plan")]
    [InlineData("propron un plan")]
    [InlineData("fabricame algo para manana")]
    [InlineData("armame algo para el 8 de octubre")]
    public async Task CreatePlanAsync_accepts_natural_plan_prompt_variants(string message)
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = await SeedPlanningWorldAsync(
            dbContext,
            destinationId,
            CreateRecommendation(
                destinationId,
                "Tsukiji Snack Walk",
                "Food",
                "Local snacks in Tokyo before dinner.",
                90));

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(message, null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.Equal("plan_between_reservations", response.Intent);
        Assert.Null(response.MissingContext);
        Assert.NotEmpty(response.Cards);
    }

    [Fact]
    public async Task CreatePlanAsync_can_plan_open_day_when_no_reservations_exist()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10)
        });
        dbContext.Recommendations.Add(CreateRecommendation(
            destinationId,
            "Open day coffee walk",
            "Food",
            "Local coffee and snacks in Tokyo.",
            60));
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Plan", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.Null(response.MissingContext);
        Assert.Single(response.Cards);
        Assert.Equal("10:00", response.Cards[0].StartTime);
    }

    [Fact]
    public async Task CreatePlanAsync_returns_missing_context_when_minimum_preferences_are_missing()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId, includeProfile: false);
        dbContext.AppUsers.Add(user);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Plan", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.NotNull(response.MissingContext);
        Assert.Equal("preferences", response.MissingContext.Field);
        Assert.Empty(response.Cards);
    }

    [Fact]
    public async Task CreatePlanAsync_guides_unknown_text_instead_of_free_chatting()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("foobar comando raro", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.NotNull(response.MissingContext);
        Assert.Equal("assistantCommand", response.MissingContext.Field);
        Assert.Contains("Que puedo pedirte", response.SuggestedReplies);
        Assert.Contains("Plan para comer", response.SuggestedReplies);
        Assert.Empty(response.Cards);
    }

    [Fact]
    public async Task CreatePlanAsync_logs_unsupported_intent_without_sampling_the_message()
    {
        const string word = "zuvetra";
        await using var dbContext = CreateDbContext();
        var user = await SeedPlanningWorldAsync(dbContext, Guid.NewGuid());
        var log = new CapturedLog<TravelChatService>();
        var service = CreateService(dbContext, logger: log);

        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(word, null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.Equal("assistantCommand", response.MissingContext?.Field);
        Assert.Contains($"Intent={TravelChatIntents.Unsupported}", log.Output);
        Assert.Contains("EventName=unsupported_command", log.Output);
        Assert.DoesNotContain(log.Output, entry => entry.Contains(word, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(log.Output, entry => entry.Contains("UnsupportedSample", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CreatePlanAsync_logs_recommendation_count_without_the_title_or_user_data()
    {
        const string title = "Zuvetra Bistro";
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = await SeedPlanningWorldAsync(dbContext, destinationId,
            CreateRecommendation(destinationId, title, "Food", "Local snacks in Tokyo before dinner.", 90));
        var log = new CapturedLog<TravelChatService>();
        var service = CreateService(dbContext, logger: log);

        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("dime un plan", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.Equal(title, Assert.Single(response.Cards).Title);
        Assert.Contains("ReturnedRecommendations=1", log.Output);
        Assert.DoesNotContain(log.Output, entry => entry.Contains(title, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(log.Output, entry => entry.Contains("TopRecommendationTitle", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Output, entry => entry.Contains(user.Id.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task CreatePlanAsync_returns_guided_help_without_requiring_preferences()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId, includeProfile: false);
        dbContext.AppUsers.Add(user);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Que puedo pedirte", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.Equal("help", response.Intent);
        Assert.Null(response.MissingContext);
        Assert.Empty(response.Cards);
        Assert.Contains("Ver mis preferencias", response.SuggestedReplies);
        Assert.Contains("Planificar", response.Message);
        Assert.Contains("Ajustar", response.Message);
        Assert.Contains("Agenda", response.Message);
        Assert.Contains("Preferencias", response.Message);
        Assert.Contains("Ayuda", response.Message);
        Assert.Contains("Evitar #culture", response.Message);
    }

    [Fact]
    public async Task CreatePlanAsync_returns_english_help_when_locale_is_en()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId, includeProfile: false);
        dbContext.AppUsers.Add(user);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("What can I ask", null, "Tokyo", new DateOnly(2026, 10, 6), null, "en-US"),
            CancellationToken.None);

        Assert.Equal("help", response.Intent);
        Assert.Contains("I can help", response.Message);
        Assert.Contains("Show my schedule", response.SuggestedReplies);
    }

    [Fact]
    public async Task CreatePlanAsync_passes_configured_prompt_version_to_model_client()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = await SeedPlanningWorldAsync(
            dbContext,
            destinationId,
            CreateRecommendation(
                destinationId,
                "Tsukiji Snack Walk",
                "Food",
                "Local snacks in Tokyo before dinner.",
                90));
        var modelClient = new CapturingTravelAiModelClient();

        var service = CreateService(
            dbContext,
            modelClient,
            new OpenAiTravelOptions { PromptVersion = "travel-chat.v-test" });
        await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Plan", null, "Tokyo", new DateOnly(2026, 10, 6), null, "en-US"),
            CancellationToken.None);

        Assert.NotNull(modelClient.LastRequest);
        Assert.Equal("travel-chat.v-test", modelClient.LastRequest!.PromptVersion);
        Assert.Equal("en-US", modelClient.LastRequest.Locale);
    }

    [Fact]
    public async Task UserProfileService_persists_real_preference_profile_patch()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId, includeProfile: false);
        dbContext.AppUsers.Add(user);
        await dbContext.SaveChangesAsync();

        var service = new UserProfileService(dbContext);
        var profile = await service.PatchProfileAsync(
            user.Id,
            new TravelPreferenceProfilePatchDto(
                ["ramen", "coffee"],
                ["vegetarian"],
                "low",
                "relaxed",
                ["Food", "Culture"],
                ["shopping"],
                true,
                15),
            CancellationToken.None);

        Assert.True(profile.HasMinimumPreferences);
        Assert.Equal("low", profile.BudgetLevel);
        Assert.Contains("Food", profile.Interests);

        var savedProfile = await dbContext.TravelPreferenceProfiles.FindAsync(user.Id);
        Assert.NotNull(savedProfile);
        Assert.Contains("vegetarian", savedProfile.DietaryRestrictions);
        Assert.Equal(15, savedProfile.MaxWalkingMinutes);
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("archived")]
    [InlineData("draft")]
    [InlineData("other-trip")]
    [InlineData("other-user")]
    public async Task SaveItineraryItem_rechecks_the_trip_before_returning_a_previous_mutation(string change)
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var place = DayRecommendation(destination, "Scope marker", "Culture");
        var user = await SeedPlanningWorldAsync(db, destination, place);
        var trip = await db.Trips.SingleAsync();
        var service = new ItineraryService(db);
        var request = new SaveItineraryItemRequest(place.Id, trip.StartsOn, new(12, 0), null,
            Guid.NewGuid(), ExpectedTripId: trip.Id);
        var saved = await service.SaveItineraryItemAsync(user, request, default);
        Assert.True(saved.Saved);
        switch (change)
        {
            case "unbound": request = request with { ExpectedTripId = null }; break;
            case "other-trip": request = request with { ExpectedTripId = Guid.NewGuid() }; break;
            case "archived": trip.IsArchived = true; break;
            case "draft": trip.PublicationStatus = TripPublicationStatus.Draft; break;
            case "other-user": trip.AppUserId = Guid.NewGuid(); break;
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var retry = await service.SaveItineraryItemAsync(user, request, default);
        Assert.False(retry.Saved);
        Assert.Null(retry.Item);
        Assert.Equal(saved.Revision, (await db.Trips.SingleAsync()).PlanRevision);
        Assert.Single(await db.Reservations.Where(item => item.ClientMutationId == request.ClientMutationId).ToListAsync());
        Assert.Single(await db.RecommendationInteractionSignals.ToListAsync());
    }

    [Fact]
    public async Task ItineraryService_saves_recommendation_as_user_itinerary_item()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        var recommendationId = Guid.NewGuid();
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10)
        });
        dbContext.Recommendations.Add(new Recommendation
        {
            Id = recommendationId,
            DestinationId = destinationId,
            Title = "Tsukiji Snack Walk",
            Category = "Food",
            Neighborhood = "Chuo, Tokyo",
            Description = "Local snacks in Tokyo before dinner.",
            Latitude = 35.665486m,
            Longitude = 139.770667m,
            SuggestedDurationMinutes = 90,
            AccessLevel = ContentAccessLevel.Free
        });
        await dbContext.SaveChangesAsync();

        var service = new ItineraryService(dbContext);
        var clientMutationId = Guid.NewGuid();
        var request = new SaveItineraryItemRequest(
            recommendationId,
            new DateOnly(2026, 10, 6),
            new TimeOnly(11, 0),
            new TimeOnly(12, 30),
            clientMutationId,
            ItineraryTimePrecision.PeriodOnly,
            ExpectedTripId: (await dbContext.Trips.SingleAsync()).Id,
            PeriodKey: "night");
        var response = await service.SaveItineraryItemAsync(
            user,
            request,
            CancellationToken.None);
        var replayedResponse = await service.SaveItineraryItemAsync(user, request, CancellationToken.None);
        var differentDayResponse = await service.SaveItineraryItemAsync(
            user,
            request with { Date = new DateOnly(2026, 10, 7), ClientMutationId = Guid.NewGuid() },
            CancellationToken.None);

        Assert.True(response.Saved);
        Assert.NotNull(response.Item);
        Assert.True(replayedResponse.Saved);
        Assert.Equal(response.Item.Id, replayedResponse.Item?.Id);
        Assert.Equal(response.Item.Id, differentDayResponse.Item?.Id);
        Assert.Equal(ScheduleItemKind.Recommendation, response.Item.PlanningKind);
        Assert.Equal(ItineraryTimePrecision.PeriodOnly, response.Item.TimePrecision);
        Assert.Equal("night", response.Item.PeriodKey);
        Assert.Equal(new TimeOnly(18, 30), response.Item.StartsAt);
        Assert.Equal(ItineraryFlexibility.Flexible, response.Item.Flexibility);
        Assert.Null(response.Item.EndsAt);
        Assert.Equal(90, response.Item.DurationMinutes);
        Assert.Equal("Plan guardado en tu itinerario.", response.Message);
        Assert.Equal(1, await dbContext.Reservations.CountAsync(reservation =>
            reservation.Trip!.AppUserId == user.Id
            && reservation.Title == "Tsukiji Snack Walk"
            && reservation.PlanningKind == ScheduleItemKind.Recommendation));
        Assert.Equal(1, await dbContext.RecommendationInteractionSignals.CountAsync(signal =>
            signal.UserId == user.Id && signal.RecommendationId == recommendationId));
    }

    [Fact]
    public async Task CreatePlanAsync_parses_date_from_message_and_uses_that_days_schedule()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10),
            Reservations =
            [
                CreateReservation("Morning tour", new TimeOnly(9, 0), "Tokyo", new DateOnly(2026, 10, 8)),
                CreateReservation("Dinner", new TimeOnly(18, 0), "Tokyo", new DateOnly(2026, 10, 8))
            ]
        });
        dbContext.Recommendations.Add(CreateRecommendation(
            destinationId,
            "October snack stop",
            "Food",
            "Local snacks in Tokyo.",
            60));
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "Proponeme planes para el 8 de octubre",
                null,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                null,
                "es-ES"),
            CancellationToken.None);

        Assert.Null(response.MissingContext);
        Assert.Single(response.Cards);
        Assert.Equal("2026-10-08", (await dbContext.TravelChatConversations.FindAsync(response.ConversationId))!.LastDate!.Value.ToString("yyyy-MM-dd"));
    }

    [Fact]
    public async Task CreatePlanAsync_returns_schedule_summary_for_schedule_intent()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10),
            Reservations = [CreateReservation("Museum", new TimeOnly(9, 0), "Tokyo")]
        });
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Ver mi agenda", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.Equal("view_schedule", response.Intent);
        Assert.Contains("Museum", response.Message);
        Assert.Empty(response.Cards);
    }

    [Fact]
    public async Task CreatePlanAsync_returns_and_updates_preferences_from_chat()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var viewResponse = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Ver mis preferencias", null, null, null, null, "es-ES"),
            CancellationToken.None);

        Assert.Equal("view_preferences", viewResponse.Intent);
        Assert.Contains("Intereses", viewResponse.Message);

        var updateResponse = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Prefiero presupuesto bajo y ritmo tranquilo", null, null, null, null, "es-ES"),
            CancellationToken.None);

        Assert.Equal("update_preferences", updateResponse.Intent);
        Assert.NotNull(updateResponse.MissingContext);
        Assert.Contains("Queres guardarlo", updateResponse.Message);

        var confirmResponse = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Si, guardar preferencia", updateResponse.ConversationId, null, null, null, "es-ES"),
            CancellationToken.None);

        var profile = await dbContext.TravelPreferenceProfiles.FindAsync(user.Id);
        Assert.Equal("update_preferences", confirmResponse.Intent);
        Assert.Equal("low", profile!.BudgetLevel);
        Assert.Equal("relaxed", profile.TravelPace);
    }

    [Fact]
    public async Task CreatePlanAsync_updates_dislikes_from_visible_tag_words()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("editar preferencia evitar culture", null, null, null, null, "es-ES"),
            CancellationToken.None);

        Assert.Equal("update_preferences", response.Intent);
        Assert.NotNull(response.MissingContext);

        var confirmResponse = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Si, guardar preferencia", response.ConversationId, null, null, null, "es-ES"),
            CancellationToken.None);

        var profile = await dbContext.TravelPreferenceProfiles.FindAsync(user.Id);
        Assert.Equal("update_preferences", confirmResponse.Intent);
        Assert.Contains("culture", profile!.Dislikes);
        Assert.DoesNotContain("Culture", profile.Interests);
    }

    [Fact]
    public async Task CreatePlanAsync_updates_dislikes_from_database_tags()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        var onsenRecommendation = CreateRecommendation(
            destinationId,
            "Kurama onsen stop",
            "Nature",
            "Relaxing mountain route.",
            90);
        onsenRecommendation.Tags = ["onsen"];
        dbContext.Recommendations.Add(onsenRecommendation);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("editar preferencia evitar onsen", null, null, null, null, "es-ES"),
            CancellationToken.None);

        Assert.NotNull(response.MissingContext);
        Assert.Contains("onsen", response.Message);

        var confirmResponse = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Si, guardar preferencia", response.ConversationId, null, null, null, "es-ES"),
            CancellationToken.None);

        var profile = await dbContext.TravelPreferenceProfiles.FindAsync(user.Id);
        Assert.Equal("update_preferences", confirmResponse.Intent);
        Assert.Contains("onsen", profile!.Dislikes);
    }

    [Fact]
    public async Task CreatePlanAsync_does_not_update_preferences_when_confirmation_is_rejected()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("editar preferencia evitar culture", null, null, null, null, "es-ES"),
            CancellationToken.None);

        var rejectResponse = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("No, solo este pedido", response.ConversationId, null, null, null, "es-ES"),
            CancellationToken.None);

        var profile = await dbContext.TravelPreferenceProfiles.FindAsync(user.Id);
        Assert.Equal("view_preferences", rejectResponse.Intent);
        Assert.DoesNotContain("culture", profile!.Dislikes);
        Assert.Contains("Culture", profile.Interests);
    }

    [Fact]
    public async Task CreatePlanAsync_uses_rejected_preference_patch_as_one_off_filter()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10)
        });
        var cultureRecommendation = CreateRecommendation(
            destinationId,
            "TeamLab Planets",
            "Culture",
            "Immersive culture in Tokyo.",
            60);
        cultureRecommendation.Tags = ["culture"];
        var foodRecommendation = CreateRecommendation(
            destinationId,
            "Ginza depachika route",
            "Food",
            "Local food in Tokyo.",
            60);
        foodRecommendation.Tags = ["food"];
        dbContext.Recommendations.AddRange(cultureRecommendation, foodRecommendation);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var confirmation = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("proponeme un plan para 2026-10-06 evitando culture", null, "Tokyo", null, null, "es-ES"),
            CancellationToken.None);

        Assert.NotNull(confirmation.MissingContext);
        Assert.Contains("culture", confirmation.Message);

        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("No, solo este pedido", confirmation.ConversationId, "Tokyo", null, null, "es-ES"),
            CancellationToken.None);

        Assert.Null(response.MissingContext);
        Assert.NotEmpty(response.Cards);
        Assert.DoesNotContain(response.Cards, card => card.Tags.Contains("culture", StringComparer.OrdinalIgnoreCase));
        Assert.Contains(response.Cards, card => card.Tags.Contains("food", StringComparer.OrdinalIgnoreCase));

        var profile = await dbContext.TravelPreferenceProfiles.FindAsync(user.Id);
        Assert.DoesNotContain("culture", profile!.Dislikes);
    }

    [Fact]
    public async Task CreatePlanAsync_uses_model_message_when_available()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10),
            Reservations =
            [
                CreateReservation("Museum", new TimeOnly(9, 0), "Tokyo"),
                CreateReservation("Dinner", new TimeOnly(18, 0), "Tokyo")
            ]
        });
        dbContext.Recommendations.Add(new Recommendation
        {
            Id = Guid.NewGuid(),
            DestinationId = destinationId,
            Title = "Tsukiji Snack Walk",
            Category = "Food",
            Neighborhood = "Chuo, Tokyo",
            Description = "Local snacks in Tokyo before dinner.",
            Latitude = 35.665486m,
            Longitude = 139.770667m,
            SuggestedDurationMinutes = 90,
            AccessLevel = ContentAccessLevel.Free
        });
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeTravelAiModelClient(new TravelAiModelResult(
                "Modelo: tenes una ventana tranquila para Tsukiji.",
                ["Menos caminata", "Guardar plan"])));

        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Plan", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.Equal("Modelo: tenes una ventana tranquila para Tsukiji.", response.Message);
        Assert.Equal(["Menos caminata", "Guardar plan"], response.SuggestedReplies);
        Assert.Single(response.Cards);
    }

    [Fact]
    public async Task CreatePlanAsync_falls_back_when_model_fails()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10),
            Reservations =
            [
                CreateReservation("Museum", new TimeOnly(9, 0), "Tokyo"),
                CreateReservation("Dinner", new TimeOnly(18, 0), "Tokyo")
            ]
        });
        dbContext.Recommendations.Add(new Recommendation
        {
            Id = Guid.NewGuid(),
            DestinationId = destinationId,
            Title = "Tsukiji Snack Walk",
            Category = "Food",
            Neighborhood = "Chuo, Tokyo",
            Description = "Local snacks in Tokyo before dinner.",
            Latitude = 35.665486m,
            Longitude = 139.770667m,
            SuggestedDurationMinutes = 90,
            AccessLevel = ContentAccessLevel.Free
        });
        await dbContext.SaveChangesAsync();

        var log = new CapturedLog<TravelChatService>();
        var service = CreateService(dbContext, new ThrowingTravelAiModelClient(), logger: log);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Plan", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.DoesNotContain(log.Output, entry => entry.Contains("marker-provider"));
        Assert.Contains("ExceptionType=InvalidOperationException", log.Output);
        Assert.Contains("Te propongo este plan", response.Message);
        Assert.Single(response.Cards);
        Assert.NotEmpty(response.SuggestedReplies);
    }

    [Fact]
    public async Task CreatePlanAsync_changes_fallback_for_less_walking_request()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10),
            Reservations =
            [
                CreateReservation("Museum", new TimeOnly(9, 0), "Tokyo"),
                CreateReservation("Dinner", new TimeOnly(18, 0), "Tokyo")
            ]
        });
        dbContext.Recommendations.AddRange(
            new Recommendation
            {
                Id = Guid.NewGuid(),
                DestinationId = destinationId,
                Title = "Nearby tea stop",
                Category = "Food",
                Neighborhood = "Chuo, Tokyo",
                Description = "Local tea and snacks in Tokyo.",
                Latitude = 35.665100m,
                Longitude = 139.770100m,
                SuggestedDurationMinutes = 45,
                AccessLevel = ContentAccessLevel.Free
            },
            new Recommendation
            {
                Id = Guid.NewGuid(),
                DestinationId = destinationId,
                Title = "Far culture walk",
                Category = "Culture",
                Neighborhood = "Chuo, Tokyo",
                Description = "A longer culture walk in Tokyo.",
                Latitude = 35.720000m,
                Longitude = 139.810000m,
                SuggestedDurationMinutes = 90,
                AccessLevel = ContentAccessLevel.Free
            });
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "Algo con menos caminata",
                null,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                new GeoPointDto(35.665000m, 139.770000m),
                "es-ES"),
            CancellationToken.None);

        Assert.StartsWith("Busque una opcion con menos caminata", response.Message);
        Assert.Equal("Nearby tea stop", response.Cards[0].Title);
        Assert.Contains("Recomendar por duracion", response.SuggestedReplies);
    }

    [Fact]
    public async Task CreatePlanAsync_uses_directed_response_for_specific_follow_up_even_when_model_returns_generic_text()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10),
            Reservations =
            [
                CreateReservation("Museum", new TimeOnly(9, 0), "Tokyo"),
                CreateReservation("Dinner", new TimeOnly(18, 0), "Tokyo")
            ]
        });
        dbContext.Recommendations.Add(new Recommendation
        {
            Id = Guid.NewGuid(),
            DestinationId = destinationId,
            Title = "Tsukiji Snack Walk",
            Category = "Food",
            Neighborhood = "Chuo, Tokyo",
            Description = "Local snacks in Tokyo before dinner.",
            Latitude = 35.665486m,
            Longitude = 139.770667m,
            SuggestedDurationMinutes = 90,
            AccessLevel = ContentAccessLevel.Free
        });
        await dbContext.SaveChangesAsync();

        var service = CreateService(
            dbContext,
            new FakeTravelAiModelClient(new TravelAiModelResult(
                "Modelo generico que no atiende el pedido.",
                ["Respuesta fija"])));
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Quiero algo de comida local", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.StartsWith("Busque algo de comida local", response.Message);
        Assert.Contains("Plan para relajar", response.SuggestedReplies);
    }

    [Fact]
    public async Task CreatePlanAsync_understands_low_cost_request_and_orders_by_price_level()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = await SeedPlanningWorldAsync(
            dbContext,
            destinationId,
            CreateRecommendation(destinationId, "Premium dinner", "Food", "Special dinner.", 60, "high"),
            CreateRecommendation(destinationId, "Budget ramen", "Food", "Simple local ramen.", 60, "low"),
            CreateRecommendation(destinationId, "Mid market", "Food", "Curated market route.", 60, "medium"));

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("proponme un plan de coste bajo", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.StartsWith("Busque una opcion de bajo costo", response.Message);
        Assert.Equal("Budget ramen", response.Cards[0].Title);
        Assert.Equal("low", response.Cards[0].EstimatedCost);
        Assert.Contains("Algo premium", response.SuggestedReplies);
    }

    [Fact]
    public async Task CreatePlanAsync_understands_high_cost_request_and_orders_by_price_level()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = await SeedPlanningWorldAsync(
            dbContext,
            destinationId,
            CreateRecommendation(destinationId, "Budget ramen", "Food", "Simple local ramen.", 60, "low"),
            CreateRecommendation(destinationId, "Premium dinner", "Food", "Special dinner.", 60, "high"),
            CreateRecommendation(destinationId, "Mid market", "Food", "Curated market route.", 60, "medium"));

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("quiero un plan de coste alto", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.StartsWith("Busque una opcion premium", response.Message);
        Assert.Equal("Premium dinner", response.Cards[0].Title);
        Assert.Equal("high", response.Cards[0].EstimatedCost);
        Assert.Contains("Coste bajo", response.SuggestedReplies);
    }

    [Theory]
    [InlineData("recomendar plan para caminar", "walking", "Evening walking route")]
    [InlineData("recomendar plan para pareja", "romantic", "Romantic riverside table")]
    [InlineData("recomendar plan nocturno", "nightlife", "Nightlife alley")]
    [InlineData("recomendar plan para bailar", "dance", "Dance club night")]
    public async Task CreatePlanAsync_uses_plan_topic_as_temporary_ranking_signal(
        string message,
        string matchingTag,
        string expectedTitle)
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var matching = CreateRecommendation(
            destinationId,
            expectedTitle,
            "Experience",
            $"Curated {matchingTag} plan in Tokyo.",
            60);
        matching.Tags = [matchingTag];

        var generic = CreateRecommendation(
            destinationId,
            "Generic market stop",
            "Experience",
            "A flexible stop in Tokyo.",
            60);
        generic.Tags = ["neighborhood"];

        var user = await SeedPlanningWorldAsync(dbContext, destinationId, generic, matching);

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(message, null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.Equal(expectedTitle, response.Cards[0].Title);
        Assert.Contains(matchingTag, response.Cards[0].Tags);
    }

    [Fact]
    public async Task CreatePlanAsync_does_not_fallback_to_food_when_dance_request_has_no_matching_content()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var food = CreateRecommendation(
            destinationId,
            "Generic dinner stop",
            "Food",
            "Local food in Tokyo.",
            60);
        food.Tags = ["food", "local food"];
        var culture = CreateRecommendation(
            destinationId,
            "Generic culture walk",
            "Culture",
            "A flexible culture walk in Tokyo.",
            60);
        culture.Tags = ["culture"];
        var user = await SeedPlanningWorldAsync(dbContext, destinationId, food, culture);

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("recomendar plan para bailar", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.StartsWith("Tenes", response.Message);
        Assert.Empty(response.Cards);
    }

    [Fact]
    public async Task CreatePlanAsync_requires_brunch_semantic_match_for_brunch_requests()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var genericFood = CreateRecommendation(
            destinationId,
            "Generic cafe stop",
            "Food",
            "Local coffee and snacks in Tokyo.",
            60);
        genericFood.Tags = ["food", "local food"];
        var brunch = CreateRecommendation(
            destinationId,
            "Omotesando brunch table",
            "Food",
            "Bright brunch cafe in Tokyo.",
            90);
        brunch.Tags = ["food"];
        var user = await SeedPlanningWorldAsync(dbContext, destinationId, genericFood, brunch);

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("quiero un brunch", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.StartsWith("Busque una opcion de brunch", response.Message);
        Assert.Equal("Omotesando brunch table", response.Cards[0].Title);
        Assert.DoesNotContain(response.Cards, card => card.Title == "Generic cafe stop");
    }

    [Fact]
    public async Task CreatePlanAsync_does_not_fallback_to_generic_food_for_brunch_request()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var genericFood = CreateRecommendation(
            destinationId,
            "Generic cafe stop",
            "Food",
            "Local coffee and snacks in Tokyo.",
            60);
        genericFood.Tags = ["food", "local food"];
        var user = await SeedPlanningWorldAsync(dbContext, destinationId, genericFood);

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("quiero un brunch", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.StartsWith("Tenes", response.Message);
        Assert.Empty(response.Cards);
    }

    [Theory]
    [InlineData("quiero templos", "Culture", "Morning temple", "Quiet temple and shrine route in Tokyo.")]
    [InlineData("recomendar jardines", "Nature", "Hidden garden", "Small garden pause in Tokyo.")]
    [InlineData("compras vintage", "Shopping", "Vintage map", "Curated vintage shops in Tokyo.")]
    [InlineData("mirador al atardecer", "Viewpoint", "Sunset deck", "Observation deck for sunset in Tokyo.")]
    [InlineData("plan de karaoke", "Nightlife", "Karaoke night", "Private karaoke rooms in Tokyo.")]
    [InlineData("quiero un onsen", "Nature", "Onsen pause", "Urban onsen and hot spring pause in Tokyo.")]
    [InlineData("barrio local", "Neighborhood", "Local alley walk", "Local neighborhood alleys in Tokyo.")]
    public async Task CreatePlanAsync_uses_semantic_facets_without_requiring_micro_tags(
        string message,
        string category,
        string expectedTitle,
        string expectedDescription)
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var generic = CreateRecommendation(
            destinationId,
            "Generic category stop",
            category,
            $"Generic {category} recommendation in Tokyo.",
            60);
        generic.Tags = [category.ToLowerInvariant()];
        var matching = CreateRecommendation(
            destinationId,
            expectedTitle,
            category,
            expectedDescription,
            60);
        matching.Tags = [category.ToLowerInvariant()];
        var user = await SeedPlanningWorldAsync(dbContext, destinationId, generic, matching);

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(message, null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.Equal(expectedTitle, response.Cards[0].Title);
        Assert.DoesNotContain(response.Cards, card => card.Title == "Generic category stop");
    }

    [Fact]
    public async Task CreatePlanAsync_does_not_fallback_to_generic_culture_for_temple_request()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var genericCulture = CreateRecommendation(
            destinationId,
            "Generic culture stop",
            "Culture",
            "A broad cultural activity in Tokyo.",
            60);
        genericCulture.Tags = ["culture"];
        var user = await SeedPlanningWorldAsync(dbContext, destinationId, genericCulture);

        var service = CreateService(dbContext);
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("quiero templos", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.StartsWith("Tenes", response.Message);
        Assert.Empty(response.Cards);
    }

    [Fact]
    public async Task CreatePlanAsync_uses_request_signals_and_reuses_conversation_context_for_followups()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10),
            Reservations =
            [
                CreateReservation("Museum", new TimeOnly(9, 0), "Tokyo"),
                CreateReservation("Dinner", new TimeOnly(18, 0), "Tokyo")
            ]
        });
        dbContext.Recommendations.Add(new Recommendation
        {
            Id = Guid.NewGuid(),
            DestinationId = destinationId,
            Title = "Vegetarian snack stop",
            Category = "Food",
            Neighborhood = "Chuo, Tokyo",
            Description = "Local snacks in Tokyo with vegetarian options.",
            Latitude = 35.665486m,
            Longitude = 139.770667m,
            SuggestedDurationMinutes = 60,
            AccessLevel = ContentAccessLevel.Free
        });
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var firstResponse = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "Quiero comida local vegetariana",
                null,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                null,
                "es-ES"),
            CancellationToken.None);

        var savedPreferences = await dbContext.TravelPreferenceProfiles.FindAsync(user.Id);
        Assert.NotNull(savedPreferences);
        Assert.Contains("Food", savedPreferences.Interests);
        Assert.DoesNotContain("vegetarian", savedPreferences.DietaryRestrictions);

        var followUp = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "Otra opcion",
                firstResponse.ConversationId,
                null,
                null,
                null,
                "es-ES"),
            CancellationToken.None);

        Assert.StartsWith("Busque algo de comida local", followUp.Message);
        Assert.Single(followUp.Cards);
        Assert.Equal("Vegetarian snack stop", followUp.Cards[0].Title);

        var conversation = await dbContext.TravelChatConversations.FindAsync(firstResponse.ConversationId);
        Assert.NotNull(conversation);
        Assert.Equal("Tokyo", conversation.LastCity);
        Assert.Equal(new DateOnly(2026, 10, 6), conversation.LastDate);
    }

    [Fact]
    public async Task CreatePlanAsync_avoids_previous_recommendations_for_alternative_followup()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10),
            Reservations =
            [
                CreateReservation("Museum", new TimeOnly(9, 0), "Tokyo"),
                CreateReservation("Dinner", new TimeOnly(18, 0), "Tokyo")
            ]
        });
        dbContext.Recommendations.AddRange(
            CreateRecommendation(destinationId, "First snack stop", "Food", "Local snacks in Tokyo.", 60),
            CreateRecommendation(destinationId, "Second cafe stop", "Food", "Local coffee and snacks in Tokyo.", 60),
            CreateRecommendation(destinationId, "Third market stop", "Food", "Local market food in Tokyo.", 60),
            CreateRecommendation(destinationId, "Zesty tea alley", "Food", "Quiet local tea in Tokyo.", 45));
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var firstResponse = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "Quiero comida local",
                null,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                null,
                "es-ES"),
            CancellationToken.None);
        var firstRecommendationIds = firstResponse.Cards
            .Select(card => card.RecommendationId)
            .ToHashSet();

        var followUp = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "Otra opcion",
                firstResponse.ConversationId,
                null,
                null,
                null,
                "es-ES"),
            CancellationToken.None);

        Assert.NotEmpty(firstResponse.Cards);
        Assert.NotEmpty(followUp.Cards);
        Assert.All(followUp.Cards, card => Assert.DoesNotContain(card.RecommendationId, firstRecommendationIds));
        Assert.Equal("Zesty tea alley", followUp.Cards[0].Title);
    }

    [Fact]
    public async Task CreatePlanAsync_excludes_explicit_recommendation_id_from_card_actions()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10),
            Reservations =
            [
                CreateReservation("Museum", new TimeOnly(9, 0), "Tokyo"),
                CreateReservation("Dinner", new TimeOnly(18, 0), "Tokyo")
            ]
        });
        dbContext.Recommendations.AddRange(
            CreateRecommendation(destinationId, "First snack stop", "Food", "Local snacks in Tokyo.", 60),
            CreateRecommendation(destinationId, "Second cafe stop", "Food", "Local coffee and snacks in Tokyo.", 60),
            CreateRecommendation(destinationId, "Third market stop", "Food", "Local market food in Tokyo.", 60),
            CreateRecommendation(destinationId, "Zesty tea alley", "Food", "Quiet local tea in Tokyo.", 45));
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);
        var firstResponse = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "Proponeme un plan",
                null,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                null,
                "es-ES"),
            CancellationToken.None);
        var replacedId = firstResponse.Cards[0].RecommendationId;

        var followUp = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                $"Reemplazar {replacedId}",
                firstResponse.ConversationId,
                null,
                null,
                null,
                "es-ES"),
            CancellationToken.None);

        Assert.False(string.IsNullOrWhiteSpace(replacedId));
        Assert.NotEmpty(followUp.Cards);
        Assert.DoesNotContain(followUp.Cards, card => card.RecommendationId == replacedId);
    }

    [Fact]
    public async Task Generic_plan_returns_different_categories_when_the_catalog_allows_it()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var cafeOne = CreateRecommendation(destinationId, "Coffee one", "Food", "Cafe in Tokyo.", 45);
        cafeOne.Tags = ["cafe", "coffee"];
        var cafeTwo = CreateRecommendation(destinationId, "Coffee two", "Food", "Another cafe in Tokyo.", 45);
        cafeTwo.Tags = ["cafe", "coffee"];
        var temple = CreateRecommendation(destinationId, "Temple visit", "Culture", "Historic temple in Tokyo.", 90);
        temple.Tags = ["culture", "temple"];
        var garden = CreateRecommendation(destinationId, "Garden walk", "Nature", "Quiet garden in Tokyo.", 75);
        garden.Tags = ["nature", "garden"];
        var shopping = CreateRecommendation(destinationId, "Design shops", "Shopping", "Local shopping in Tokyo.", 60);
        shopping.Tags = ["shopping", "design"];
        var user = await SeedPlanningWorldAsync(dbContext, destinationId, cafeOne, cafeTwo, temple, garden, shopping);
        var service = CreateService(dbContext);

        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Proponeme un plan", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.Equal(3, response.Cards.Count);
        Assert.True(response.Cards.Count(card => card.Title.StartsWith("Coffee", StringComparison.Ordinal)) <= 1);
        Assert.Equal(3, response.Cards.Select(card => card.Title switch
        {
            var title when title.StartsWith("Coffee", StringComparison.Ordinal) => "food",
            "Temple visit" => "culture",
            "Garden walk" => "nature",
            "Design shops" => "shopping",
            _ => card.Title
        }).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task CreatePlanAsync_does_not_echo_model_saved_claims_without_backend_confirmation()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = await SeedPlanningWorldAsync(
            dbContext,
            destinationId,
            CreateRecommendation(destinationId, "Tsukiji Snack Walk", "Food", "Local snacks in Tokyo.", 60));

        var service = CreateService(
            dbContext,
            new FakeTravelAiModelClient(new TravelAiModelResult(
                "Listo, quedo guardado en tu agenda.",
                ["Ver agenda"])));
        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Proponeme un plan", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        Assert.Single(response.Cards);
        Assert.DoesNotContain("guardado", response.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("guardada", response.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("saved", response.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreatePlanAsync_schedule_chip_returns_schedule_even_after_prior_model_response()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var user = await SeedPlanningWorldAsync(
            dbContext,
            destinationId,
            CreateRecommendation(destinationId, "Tsukiji Snack Walk", "Food", "Local snacks in Tokyo.", 60));

        var service = CreateService(
            dbContext,
            new FakeTravelAiModelClient(new TravelAiModelResult(
                "Texto del plan anterior que no debe copiarse.",
                ["Ver mi agenda"])));
        var firstResponse = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Proponeme un plan", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES"),
            CancellationToken.None);

        var scheduleResponse = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("Ver mi agenda", firstResponse.ConversationId, "Tokyo", null, null, "es-ES"),
            CancellationToken.None);

        Assert.Equal("view_schedule", scheduleResponse.Intent);
        Assert.Contains("Tu agenda", scheduleResponse.Message);
        Assert.Contains("Museum", scheduleResponse.Message);
        Assert.DoesNotContain("Texto del plan anterior", scheduleResponse.Message);
        Assert.Empty(scheduleResponse.Cards);
    }

    [Fact]
    public async Task CreatePlanAsync_one_off_avoid_filter_uses_canonical_tag_aliases()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var onsenRecommendation = CreateRecommendation(
            destinationId,
            "Hakone onsen pause",
            "Wellness",
            "Thermal bath route in Tokyo.",
            60);
        onsenRecommendation.Tags = ["onsen"];
        var foodRecommendation = CreateRecommendation(
            destinationId,
            "Ginza depachika route",
            "Food",
            "Local food in Tokyo.",
            60);
        foodRecommendation.Tags = ["food"];
        var user = await SeedPlanningWorldAsync(dbContext, destinationId, onsenRecommendation, foodRecommendation);

        var service = CreateService(dbContext);
        var confirmation = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "proponeme un plan para 2026-10-06 evitando baños termales",
                null,
                "Tokyo",
                null,
                null,
                "es-ES"),
            CancellationToken.None);

        Assert.Equal("update_preferences", confirmation.Intent);
        Assert.NotNull(confirmation.MissingContext);
        Assert.Contains("onsen", confirmation.Message);

        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest("No, solo este pedido", confirmation.ConversationId, "Tokyo", null, null, "es-ES"),
            CancellationToken.None);

        Assert.Null(response.MissingContext);
        Assert.NotEmpty(response.Cards);
        Assert.DoesNotContain(response.Cards, card => card.Tags.Contains("onsen", StringComparer.OrdinalIgnoreCase));
        Assert.Contains(response.Cards, card => card.Tags.Contains("food", StringComparer.OrdinalIgnoreCase));

        var profile = await dbContext.TravelPreferenceProfiles.FindAsync(user.Id);
        Assert.DoesNotContain("onsen", profile!.Dislikes);
    }

    [Fact]
    public async Task Conversation_eval_handles_guided_plan_followups_and_confirmed_actions()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var firstFood = CreateRecommendation(
            destinationId,
            "First snack stop",
            "Food",
            "Local food in Tokyo.",
            60,
            "medium");
        firstFood.Tags = ["food", "local food"];
        var secondFood = CreateRecommendation(
            destinationId,
            "Second tea stop",
            "Food",
            "Local tea and snacks in Tokyo.",
            45,
            "low");
        secondFood.Tags = ["food", "local food"];
        var freeFood = CreateRecommendation(
            destinationId,
            "Free market stroll",
            "Food",
            "Free market route in Tokyo.",
            45,
            "free");
        freeFood.Tags = ["food", "walking"];
        var highFood = CreateRecommendation(
            destinationId,
            "Premium sushi counter",
            "Food",
            "Premium food counter in Tokyo.",
            75,
            "high");
        highFood.Tags = ["food", "premium"];
        var culture = CreateRecommendation(
            destinationId,
            "Culture gallery pause",
            "Culture",
            "Small culture gallery in Tokyo.",
            60,
            "medium");
        culture.Tags = ["culture", "art"];

        var user = await SeedPlanningWorldAsync(
            dbContext,
            destinationId,
            firstFood,
            secondFood,
            freeFood,
            highFood,
            culture);

        var service = CreateService(
            dbContext,
            new FakeTravelAiModelClient(new TravelAiModelResult(
                "Texto del modelo controlado para plan.",
                ["Ver mi agenda"])));

        var firstPlan = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "Proponeme un plan para 2026-10-06",
                null,
                "Tokyo",
                null,
                null,
                "es-ES"),
            CancellationToken.None);
        var firstPlanIds = firstPlan.Cards.Select(card => card.RecommendationId).ToHashSet();

        var alternative = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "Otra opcion",
                firstPlan.ConversationId,
                null,
                null,
                null,
                "es-ES"),
            CancellationToken.None);

        var avoidCultureConfirmation = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "proponeme un plan para 2026-10-06 evitando culture",
                null,
                "Tokyo",
                null,
                null,
                "es-ES"),
            CancellationToken.None);
        var oneOffAvoidCulture = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "No, solo este pedido",
                avoidCultureConfirmation.ConversationId,
                "Tokyo",
                null,
                null,
                "es-ES"),
            CancellationToken.None);

        Assert.NotNull(avoidCultureConfirmation.MissingContext);
        Assert.Null(oneOffAvoidCulture.MissingContext);
        Assert.DoesNotContain(
            oneOffAvoidCulture.Cards,
            card => card.Tags.Contains("culture", StringComparer.OrdinalIgnoreCase));
        var profileAfterOneOff = await dbContext.TravelPreferenceProfiles.FindAsync(user.Id);
        Assert.DoesNotContain("culture", profileAfterOneOff!.Dislikes);

        var persistentPreferenceConfirmation = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "editar preferencia evitar culture",
                null,
                null,
                null,
                null,
                "es-ES"),
            CancellationToken.None);
        var persistentPreferenceApplied = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "Si, guardar preferencia",
                persistentPreferenceConfirmation.ConversationId,
                null,
                null,
                null,
                "es-ES"),
            CancellationToken.None);

        var lowCost = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "proponeme un plan de coste bajo",
                null,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                null,
                "es-ES"),
            CancellationToken.None);
        var highCost = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "proponeme un plan de coste alto",
                null,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                null,
                "es-ES"),
            CancellationToken.None);

        var schedule = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "Ver mi agenda",
                firstPlan.ConversationId,
                "Tokyo",
                null,
                null,
                "es-ES"),
            CancellationToken.None);
        var saveWithoutCardConfirmation = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "guardar plan",
                firstPlan.ConversationId,
                "Tokyo",
                null,
                null,
                "es-ES"),
            CancellationToken.None);

        Assert.Null(firstPlan.MissingContext);
        Assert.NotEmpty(firstPlan.Cards);
        Assert.NotEmpty(alternative.Cards);
        Assert.All(alternative.Cards, card => Assert.DoesNotContain(card.RecommendationId, firstPlanIds));
        Assert.Equal("update_preferences", persistentPreferenceApplied.Intent);
        var profileAfterPersistentPreference = await dbContext.TravelPreferenceProfiles.FindAsync(user.Id);
        Assert.Contains("culture", profileAfterPersistentPreference!.Dislikes);
        Assert.Equal("free", lowCost.Cards[0].EstimatedCost);
        Assert.Equal("high", highCost.Cards[0].EstimatedCost);
        Assert.Equal("view_schedule", schedule.Intent);
        Assert.Contains("Museum", schedule.Message);
        Assert.NotNull(saveWithoutCardConfirmation.MissingContext);
        Assert.Equal("confirmation", saveWithoutCardConfirmation.MissingContext.Field);
        Assert.DoesNotContain("guardado", saveWithoutCardConfirmation.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Guided_plan_keeps_category_and_accumulates_seen_alternatives()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var cheapFood = CreateRecommendation(destinationId, "Cheap ramen", "Food", "Ramen in Tokyo.", 45, "low");
        cheapFood.Tags = ["food", "ramen"];
        var mediumFood = CreateRecommendation(destinationId, "Local dinner", "Food", "Dinner in Tokyo.", 60, "medium");
        mediumFood.Tags = ["food", "local"];
        var premiumFood = CreateRecommendation(destinationId, "Premium dinner", "Food", "Premium dinner in Tokyo.", 60, "high");
        premiumFood.Tags = ["food", "dinner"];
        var cheapCulture = CreateRecommendation(destinationId, "Free gallery", "Culture", "Culture in Tokyo.", 45, "free");
        cheapCulture.Tags = ["culture", "art"];
        var user = await SeedPlanningWorldAsync(dbContext, destinationId, cheapFood, mediumFood, premiumFood, cheapCulture);
        var service = CreateService(dbContext);
        var criteria = new GuidedPlanCriteriaDto(
            GuidedTravelCategories.Food,
            GuidedTravelPriorities.Budget,
            Budget: "low");

        var first = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "guided",
                null,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                null,
                "es-ES",
                new GuidedTravelActionDto(GuidedTravelActions.Recommend),
                criteria),
            CancellationToken.None);
        var second = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "guided",
                first.ConversationId,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                null,
                "es-ES",
                new GuidedTravelActionDto(
                    GuidedTravelActions.Alternative,
                    RecommendationId: first.Cards[0].RecommendationId),
                criteria),
            CancellationToken.None);
        var exhausted = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "guided",
                first.ConversationId,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                null,
                "es-ES",
                new GuidedTravelActionDto(GuidedTravelActions.Alternative),
                criteria),
            CancellationToken.None);

        Assert.Equal(2, first.Cards.Count);
        Assert.Equal(["Cheap ramen", "Local dinner"], first.Cards.Select(card => card.Title));
        var replacement = Assert.Single(second.Cards);
        Assert.Equal("Premium dinner", replacement.Title);
        Assert.DoesNotContain(second.Cards, card => card.RecommendationId == first.Cards[1].RecommendationId);
        Assert.Empty(exhausted.Cards);
        Assert.Equal("adjust", exhausted.GuidedQuestion?.Id);
        Assert.Equal(GuidedTravelCategories.Food, exhausted.Criteria?.Category);
        Assert.DoesNotContain(first.Cards.Concat(second.Cards), card => card.Title == "Free gallery");
    }

    [Fact]
    public async Task Full_day_plan_returns_five_distinct_timed_stops()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var cafe = CreateRecommendation(destinationId, "Kissa morning cafe", "Food", "Coffee and breakfast in Tokyo.", 60, "low");
        cafe.Tags = ["food", "cafe", "breakfast"];
        var temple = CreateRecommendation(destinationId, "Historic temple", "Culture", "Temple and history in Tokyo.", 90, "free");
        temple.Tags = ["culture", "temple", "history"];
        var lunch = CreateRecommendation(destinationId, "Local ramen lunch", "Food", "Ramen lunch in Tokyo.", 60, "medium");
        lunch.Tags = ["food", "lunch", "ramen"];
        var neighborhood = CreateRecommendation(destinationId, "Yanaka neighborhood walk", "Culture", "A cultural neighborhood walk in Tokyo.", 120, "free");
        neighborhood.Tags = ["culture", "walk", "neighborhood"];
        var dinner = CreateRecommendation(destinationId, "Izakaya dinner", "Food", "Izakaya dinner in Tokyo.", 90, "medium");
        dinner.Tags = ["food", "dinner", "izakaya"];
        var alreadyUsed = CreateRecommendation(destinationId, "Used garden", "Nature", "Garden in Tokyo.", 60, "free");
        alreadyUsed.Tags = ["nature", "garden"];
        var user = await SeedPlanningWorldAsync(dbContext, destinationId, cafe, temple, lunch, neighborhood, dinner, alreadyUsed);
        dbContext.Reservations.RemoveRange(await dbContext.Reservations.ToListAsync());
        var trip = await dbContext.Trips.AsNoTracking().SingleAsync();
        var usedReservation = CreateReservation(alreadyUsed.Title, new TimeOnly(14, 0), "Tokyo", new DateOnly(2026, 10, 7));
        usedReservation.TripId = trip.Id;
        usedReservation.RecommendationId = alreadyUsed.Id;
        dbContext.Reservations.Add(usedReservation);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "full day",
                null,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                null,
                "es-ES",
                new GuidedTravelActionDto(GuidedTravelActions.FullDay, OptionId: "fixed-test-seed"),
                new GuidedPlanCriteriaDto(GuidedTravelCategories.Culture, Budget: "medium")),
            CancellationToken.None);

        Assert.Null(response.MissingContext);
        Assert.Equal(5, response.Cards.Count);
        Assert.Equal(5, response.Cards.Select(card => card.RecommendationId).Distinct().Count());
        Assert.Equal(["09:00", "10:30", "13:00", "16:00", "19:30"], response.Cards.Select(card => card.StartTime));
        Assert.All(response.Cards, card => Assert.True(card.IsPeriodOnly));
        Assert.Contains("Café de mañana", response.Cards[0].Subtitle);
        Assert.Contains("Almuerzo", response.Cards[2].Subtitle);
        Assert.Contains("Lugar de tarde", response.Cards[3].Subtitle);
        Assert.Contains("Cena", response.Cards[4].Subtitle);
        Assert.DoesNotContain(response.Cards, card => card.RecommendationId == alreadyUsed.Id.ToString());
    }

    [Fact]
    public async Task Guided_plan_does_not_require_saved_preferences()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var food = CreateRecommendation(destinationId, "Local ramen", "Food", "Ramen in Tokyo.", 60, "low");
        food.Tags = ["food", "ramen"];
        var user = await SeedPlanningWorldAsync(dbContext, destinationId, food);
        dbContext.TravelPreferenceProfiles.Remove(user.TravelPreferenceProfile!);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);

        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "guided",
                null,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                null,
                "es-ES",
                new GuidedTravelActionDto(GuidedTravelActions.Recommend),
                new GuidedPlanCriteriaDto(
                    GuidedTravelCategories.Food,
                    GuidedTravelPriorities.Budget,
                    Budget: "low")),
            CancellationToken.None);

        Assert.Null(response.MissingContext);
        Assert.Single(response.Cards);
        Assert.Equal("Local ramen", response.Cards[0].Title);
    }

    [Fact]
    public async Task Guided_distance_requires_location_and_offers_a_stable_choice()
    {
        await using var dbContext = CreateDbContext();
        var destinationId = Guid.NewGuid();
        var food = CreateRecommendation(destinationId, "Local lunch", "Food", "Food in Tokyo.", 60, "medium");
        food.Tags = ["food"];
        var user = await SeedPlanningWorldAsync(dbContext, destinationId, food);
        var service = CreateService(dbContext);

        var response = await service.CreatePlanAsync(
            user,
            new TravelChatRequest(
                "guided",
                null,
                "Tokyo",
                new DateOnly(2026, 10, 6),
                null,
                "en-US",
                new GuidedTravelActionDto(GuidedTravelActions.Recommend),
                new GuidedPlanCriteriaDto(
                    GuidedTravelCategories.Food,
                    GuidedTravelPriorities.Distance,
                    MaxWalkingMinutes: 15)),
            CancellationToken.None);

        Assert.Empty(response.Cards);
        Assert.Equal("location", response.GuidedQuestion?.Id);
        Assert.Contains(response.GuidedQuestion!.Options, option => option.Id == "location.skip");
    }

    private static TravelCompanionDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TravelCompanionDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new TravelCompanionDbContext(options);
    }

    [Fact]
    public async Task Full_day_ignores_saved_and_submitted_preferences_and_needs_no_profile()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var cafe = DayRecommendation(destination, "Cafe", "Food", "high");
        var museum = DayRecommendation(destination, "Museum", "Culture", "high");
        var user = await SeedPlanningWorldAsync(db, destination, cafe, museum);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        user.TravelPreferenceProfile!.Dislikes = ["food", "culture"];
        await db.SaveChangesAsync();
        var service = CreateService(db);
        var request = DayRequest() with { Criteria = new(GuidedTravelCategories.Nature, Budget: "low", MaxWalkingMinutes: 15) };
        var first = await service.CreatePlanAsync(user, request, CancellationToken.None);
        db.TravelPreferenceProfiles.Remove(user.TravelPreferenceProfile);
        await db.SaveChangesAsync();
        var second = await service.CreatePlanAsync(user, request with { Criteria = null }, CancellationToken.None);
        Assert.Null(first.MissingContext);
        Assert.Equal(2, first.Cards.Count);
        Assert.Equal(first.Cards.Select(card => card.RecommendationId), second.Cards.Select(card => card.RecommendationId));
        Assert.All(first.Cards, card => Assert.DoesNotContain(card.WhyItFits, reason => reason.Contains("preferenc")));
    }

    [Fact]
    public async Task Full_day_adds_ideas_in_occupied_slots_and_warns_about_long_transfers()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var cafe = DayRecommendation(destination, "Cafe", "Food");
        var museum = DayRecommendation(destination, "Museum", "Culture");
        museum.Latitude += 0.1m;
        var lunch = DayRecommendation(destination, "Lunch", "Food");
        var park = DayRecommendation(destination, "Park", "Nature");
        var dinner = DayRecommendation(destination, "Dinner", "Food");
        var user = await SeedPlanningWorldAsync(db, destination, cafe, museum, lunch, park, dinner);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        db.Reservations.AddRange(DayReservation(trip.Id, cafe, new(9, 0)), DayReservation(trip.Id, lunch, new(13, 0)));
        await db.SaveChangesAsync();
        var response = await CreateService(db).CreatePlanAsync(user, DayRequest(), CancellationToken.None);
        Assert.Equal(["10:30", "13:00", "16:00"], response.Cards.Select(card => card.StartTime));
        Assert.DoesNotContain(response.Cards, card => card.RecommendationId == cafe.Id.ToString() || card.RecommendationId == lunch.Id.ToString());
        Assert.Contains(response.Cards, card => card.HasLongTransfer && card.Warnings.Any(warning => warning.Contains("línea recta")));
        Assert.Equal(2, await db.Reservations.CountAsync());
    }

    [Fact]
    public async Task Full_day_adds_alternatives_and_explicit_batch_replaces_only_selected_events()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var plans = new[] { DayRecommendation(destination, "Cafe", "Food"), DayRecommendation(destination, "Museum", "Culture"),
            DayRecommendation(destination, "Lunch", "Food"), DayRecommendation(destination, "Park", "Nature"), DayRecommendation(destination, "Dinner", "Food") };
        var alternatives = new[] { DayRecommendation(destination, "Gallery", "Culture"), DayRecommendation(destination, "Garden", "Nature") };
        var user = await SeedPlanningWorldAsync(db, destination, plans.Concat(alternatives).ToArray());
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        TimeOnly[] times = [new(9, 0), new(10, 30), new(13, 0), new(16, 0), new(19, 30)];
        var reservations = plans.Select((plan, index) => DayReservation(trip.Id, plan, times[index])).ToArray();
        db.Reservations.AddRange(reservations);
        await db.SaveChangesAsync();
        var service = CreateService(db);
        var complete = await service.CreatePlanAsync(user, DayRequest(), CancellationToken.None);
        Assert.Equal("day_plan", complete.Intent);
        Assert.Equal(2, complete.Cards.Count);
        Assert.All(complete.Cards, card => Assert.Null(card.ReservationId));
        var batch = await service.CreatePlanAsync(user, DayRequest(reservations[1].Id, reservations[3].Id), CancellationToken.None);
        Assert.Equal(2, batch.Cards.Count);
        Assert.Equal(["10:30", "16:00"], batch.Cards.Select(card => card.StartTime));
        Assert.All(batch.Cards, card => Assert.Contains(card.RecommendationId, alternatives.Select(item => item.Id.ToString())));
        Assert.Equal(5, await db.Reservations.CountAsync());
        var invalid = await service.CreatePlanAsync(user, DayRequest(Guid.NewGuid()), CancellationToken.None);
        Assert.Equal("selection", invalid.MissingContext?.Field);
    }

    [Theory]
    [InlineData("closer", "cheaper", "Near cheap")]
    [InlineData("farther", "dearer", "Far expensive")]
    public async Task Day_replacement_combines_optional_relative_distance_and_price(string distance, string budget, string expected)
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var cafe = DayRecommendation(destination, "Cafe", "Food");
        var original = DayRecommendation(destination, "Original", "Culture");
        original.Latitude += 0.05m;
        var near = DayRecommendation(destination, "Near cheap", "Culture", "low");
        near.Latitude += 0.01m;
        var far = DayRecommendation(destination, "Far expensive", "Culture", "high");
        far.Latitude += 0.1m;
        var user = await SeedPlanningWorldAsync(db, destination, cafe, original, near, far);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        var reservation = DayReservation(trip.Id, original, new(10, 30));
        db.Reservations.AddRange(DayReservation(trip.Id, cafe, new(9, 0)), reservation);
        await db.SaveChangesAsync();
        var request = DayRequest(reservation.Id);
        request = request with { GuidedAction = request.GuidedAction! with { DistanceAdjustment = distance, BudgetAdjustment = budget } };
        var response = await CreateService(db).CreatePlanAsync(user, request, CancellationToken.None);
        Assert.Equal(expected, Assert.Single(response.Cards).Title);
        Assert.Equal(reservation.Id.ToString(), response.Cards[0].ReservationId);
        Assert.Equal(original.Id, response.Cards[0].ReplacesRecommendationId);
    }

    [Theory]
    [InlineData("Traveler")]
    [InlineData("Yuku")]
    [InlineData("Google Places")]
    [InlineData(null)]
    public async Task Manual_and_map_events_are_protected_even_when_legacy_flexibility_is_flexible(string? source)
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var original = DayRecommendation(destination, "Original", "Culture");
        var alternative = DayRecommendation(destination, "Alternative", "Culture");
        var user = await SeedPlanningWorldAsync(db, destination, original, alternative);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        var reservation = DayReservation(trip.Id, original, new(10, 30));
        reservation.SourceName = source;
        reservation.Flexibility = ItineraryFlexibility.Flexible;
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync();

        var plan = await CreateService(db).CreatePlanAsync(user, DayRequest(reservation.Id), CancellationToken.None);
        Assert.Empty(plan.Cards);
        var saved = await new ItineraryService(db).SaveItineraryItemAsync(user,
            new SaveItineraryItemRequest(alternative.Id, reservation.Date, reservation.StartsAt, null,
                Guid.NewGuid(), ReplaceReservationId: reservation.Id, ExpectedRecommendationId: original.Id, ExpectedTripId: reservation.TripId),
            CancellationToken.None);
        Assert.False(saved.Saved);
        Assert.Equal(original.Id, (await db.Reservations.SingleAsync()).RecommendationId);
    }

    [Fact]
    public async Task Personalized_day_uses_interests_and_pace_without_changing_a_fixed_reservation()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var gallery = DayRecommendation(destination, "Art gallery", "Culture", "free");
        gallery.Tags = ["art", "gallery"];
        var temple = DayRecommendation(destination, "Temple", "Culture", "free");
        temple.Tags = ["history", "temple"];
        var garden = DayRecommendation(destination, "Garden", "Nature", "low");
        garden.Tags = ["nature", "garden"];
        var user = await SeedPlanningWorldAsync(db, destination, gallery, temple, garden);
        var trip = await db.Trips.Include(item => item.Reservations).SingleAsync();
        db.Reservations.RemoveRange(trip.Reservations);
        var lunch = CreateReservation("Confirmed lunch", new TimeOnly(13, 0), "Tokyo");
        lunch.TripId = trip.Id;
        lunch.PlanningKind = ScheduleItemKind.ConfirmedReservation;
        lunch.Flexibility = ItineraryFlexibility.ConfirmedReservation;
        db.Reservations.Add(lunch);
        await db.SaveChangesAsync();

        var response = await CreateService(db).CreatePlanAsync(user, new TravelChatRequest(
            "Personalize day", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES",
            new GuidedTravelActionDto(GuidedTravelActions.FullDay, "art-day")
            {
                PlanningMode = "personalized", TripId = trip.Id, ExpectedRevision = trip.PlanRevision
            },
            new GuidedPlanCriteriaDto(Budget: "medium")
            {
                TravelPace = "relaxed", Interests = ["culture", "art"]
            }), CancellationToken.None);

        Assert.Null(response.MissingContext);
        Assert.Equal(2, response.Cards.Count);
        Assert.Contains(response.Cards, card => card.Title == "Art gallery"
            && card.WhyItFits.Any(reason => reason.Contains("cultura", StringComparison.OrdinalIgnoreCase)));
        Assert.All(response.Cards, card => Assert.True(card.IsPeriodOnly));
        Assert.All(response.Cards, card => Assert.Null(card.ReservationId));
        Assert.Equal(lunch.Id, (await db.Reservations.SingleAsync()).Id);
    }

    [Theory]
    [InlineData(false, "relaxed", 5)]
    [InlineData(true, "relaxed", 3)]
    [InlineData(true, "balanced", 4)]
    [InlineData(true, "efficient", 5)]
    public async Task New_day_proposals_ignore_existing_plan_count_and_can_be_saved(bool personalized, string pace, int expected)
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var plans = Enumerable.Range(0, 10).Select(index =>
            DayRecommendation(destination, $"Old plan {index}", "Culture")).ToArray();
        var fresh = new[] { DayRecommendation(destination, "New cafe", "Food"),
            DayRecommendation(destination, "New gallery", "Culture"),
            DayRecommendation(destination, "New lunch", "Food"),
            DayRecommendation(destination, "New garden", "Nature"),
            DayRecommendation(destination, "New dinner", "Food") };
        var user = await SeedPlanningWorldAsync(db, destination, plans.Concat(fresh).ToArray());
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        foreach (var plan in plans)
        {
            var saved = DayReservation(trip.Id, plan, new(13, 0));
            if (plan == plans[0])
            {
                saved.StartsAt = new(8, 0);
                saved.EndsAt = new(23, 0);
                saved.TimePrecision = ItineraryTimePrecision.Exact;
                saved.PlanningKind = ScheduleItemKind.ConfirmedReservation;
                saved.Flexibility = ItineraryFlexibility.ConfirmedReservation;
            }
            db.Reservations.Add(saved);
        }
        await db.SaveChangesAsync();
        var request = DayRequest() with
        {
            GuidedAction = new GuidedTravelActionDto(GuidedTravelActions.FullDay, "new-day")
            {
                PlanningMode = personalized ? "personalized" : null,
                TripId = personalized ? trip.Id : null,
                ExpectedRevision = personalized ? trip.PlanRevision : null
            },
            Criteria = personalized ? new GuidedPlanCriteriaDto(Budget: "medium") { TravelPace = pace } : null
        };
        var response = await CreateService(db).CreatePlanAsync(user, request, CancellationToken.None);
        Assert.Null(response.MissingContext);
        Assert.Equal("day_plan", response.Intent);
        Assert.Equal(expected, response.Cards.Count);
        Assert.DoesNotContain("seleccionaste", response.Message);
        Assert.All(response.Cards, card => { Assert.Null(card.ReservationId); Assert.True(card.IsPeriodOnly); });
        Assert.Equal(10, await db.Reservations.CountAsync());
        var service = new ItineraryService(db);
        foreach (var card in response.Cards)
        {
            var saved = await service.SaveItineraryItemAsync(user, new SaveItineraryItemRequest(
                Guid.Parse(card.RecommendationId!), new(2026, 10, 6), TimeOnly.Parse(card.StartTime!), null,
                Guid.NewGuid(), TimePrecision: ItineraryTimePrecision.PeriodOnly, ExpectedTripId: trip.Id, PeriodKey: card.PeriodKey), CancellationToken.None);
            Assert.True(saved.Saved);
        }
        Assert.Equal(10 + expected, await db.Reservations.CountAsync());
        Assert.All(plans, plan => Assert.Contains(db.Reservations, item => item.RecommendationId == plan.Id));
    }

    [Fact]
    public async Task Personalized_day_requires_dietary_evidence_and_rejects_a_stale_revision()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var unknownCafe = DayRecommendation(destination, "Cafe without dietary details", "Food");
        var veganCafe = DayRecommendation(destination, "Vegan cafe", "Food");
        veganCafe.Tags = ["vegan", "cafe"];
        var gallery = DayRecommendation(destination, "Gallery", "Culture");
        var user = await SeedPlanningWorldAsync(db, destination, unknownCafe, veganCafe, gallery);
        var trip = await db.Trips.SingleAsync();
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        (await db.TravelPreferenceProfiles.SingleAsync(item => item.UserId == user.Id))
            .DietaryRestrictions = ["vegan"];
        await db.SaveChangesAsync();
        var request = new TravelChatRequest("Personalize day", null, "Tokyo", new DateOnly(2026, 10, 6),
            null, "es-ES", new GuidedTravelActionDto(GuidedTravelActions.FullDay)
            {
                PlanningMode = "personalized", TripId = trip.Id, ExpectedRevision = trip.PlanRevision
            }, new GuidedPlanCriteriaDto(Budget: "medium") { TravelPace = "relaxed" });

        var result = await CreateService(db).CreatePlanAsync(user, request, CancellationToken.None);
        Assert.DoesNotContain(result.Cards, card => card.RecommendationId == unknownCafe.Id.ToString());
        Assert.Contains(result.Cards, card => card.RecommendationId == veganCafe.Id.ToString());
        Assert.All(result.Cards, card => Assert.Null(card.ReservationId));

        var stale = await CreateService(db).CreatePlanAsync(user, request with
        {
            GuidedAction = request.GuidedAction! with { ExpectedRevision = trip.PlanRevision + 1 }
        }, CancellationToken.None);
        Assert.Equal("stale", stale.MissingContext?.Field);
        Assert.Empty(stale.Cards);
    }

    [Fact]
    public async Task Personalized_day_skips_a_different_city_and_an_overnight_flight()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var tokyoCafe = DayRecommendation(destination, "Tokyo cafe", "Food");
        tokyoCafe.Latitude = 0;
        tokyoCafe.Longitude = 0;
        var osakaDinner = DayRecommendation(destination, "Osaka dinner", "Food");
        osakaDinner.Neighborhood = "Namba, Osaka";
        osakaDinner.Description = "Dinner in Osaka";
        var user = await SeedPlanningWorldAsync(db, destination, tokyoCafe, osakaDinner);
        var trip = await db.Trips.SingleAsync();
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var flight = CreateReservation("Flight to Osaka", new TimeOnly(18, 0), "Tokyo");
        flight.TripId = trip.Id;
        flight.Type = ReservationType.Flight;
        flight.EndsOn = new DateOnly(2026, 10, 7);
        flight.EndsAt = new TimeOnly(2, 0);
        flight.Flexibility = ItineraryFlexibility.ConfirmedReservation;
        db.Reservations.Add(flight);
        await db.SaveChangesAsync();

        var result = await CreateService(db).CreatePlanAsync(user, new TravelChatRequest(
            "Personalize day", null, "Tokyo", new DateOnly(2026, 10, 6), null, "es-ES",
            new GuidedTravelActionDto(GuidedTravelActions.FullDay)
            {
                PlanningMode = "personalized", TripId = trip.Id, ExpectedRevision = trip.PlanRevision
            }, new GuidedPlanCriteriaDto(Budget: "medium") { TravelPace = "efficient" }), CancellationToken.None);

        Assert.DoesNotContain(result.Cards, card => card.RecommendationId == osakaDinner.Id.ToString());
        Assert.DoesNotContain(result.Cards, card => card.StartTime == "19:30");
        Assert.DoesNotContain(result.Cards.SelectMany(card => card.WhyItFits),
            reason => reason.Contains("Cerca", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(flight.Id, (await db.Reservations.SingleAsync()).Id);
    }

    [Fact]
    public async Task Save_replacement_preserves_identity_is_idempotent_and_rejects_stale_or_foreign_targets()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var original = DayRecommendation(destination, "Original", "Culture");
        var alternative = DayRecommendation(destination, "Alternative", "Culture");
        var user = await SeedPlanningWorldAsync(db, destination, original, alternative);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        var reservation = DayReservation(trip.Id, original, new(10, 30));
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync();
        var service = new ItineraryService(db);
        var request = new SaveItineraryItemRequest(alternative.Id, reservation.Date, reservation.StartsAt, null,
            Guid.NewGuid(), ReplaceReservationId: reservation.Id, ExpectedRecommendationId: original.Id, ExpectedTripId: trip.Id);
        Assert.False((await service.SaveItineraryItemAsync(user, request with { ReplaceReservationId = Guid.NewGuid() }, CancellationToken.None)).Saved);
        Assert.False((await service.SaveItineraryItemAsync(user, request with { ExpectedRecommendationId = Guid.NewGuid() }, CancellationToken.None)).Saved);
        var saved = await service.SaveItineraryItemAsync(user, request, CancellationToken.None);
        var replay = await service.SaveItineraryItemAsync(user, request, CancellationToken.None);
        Assert.True(saved.Saved);
        Assert.Equal(reservation.Id, saved.Item?.Id);
        Assert.Equal(alternative.Id, saved.Item?.RecommendationId);
        Assert.Equal(saved.Revision, replay.Revision);
        Assert.Single(await db.Reservations.ToListAsync());
        Assert.False((await service.SaveItineraryItemAsync(user, request with { ClientMutationId = Guid.NewGuid() }, CancellationToken.None)).Saved);
    }

    [Fact]
    public async Task Day_plan_warns_about_the_next_existing_event_and_does_not_fill_meals_with_coffee()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var cafe = DayRecommendation(destination, "Cafe", "Food");
        var museum = DayRecommendation(destination, "Museum", "Culture");
        museum.Latitude += 0.1m;
        var user = await SeedPlanningWorldAsync(db, destination, cafe, museum);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        db.Reservations.Add(DayReservation(trip.Id, museum, new(10, 30)));
        await db.SaveChangesAsync();
        var response = await CreateService(db).CreatePlanAsync(user, DayRequest(), CancellationToken.None);
        var card = Assert.Single(response.Cards);
        Assert.Equal("09:00", card.StartTime);
        Assert.True(card.HasLongTransfer);
        Assert.Contains("Museum", Assert.Single(card.Warnings));
    }

    [Fact]
    public async Task Day_replacement_does_not_relax_unknown_price_or_replace_confirmed_events()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var original = DayRecommendation(destination, "Original", "Culture");
        original.IsPriceKnown = false;
        var alternative = DayRecommendation(destination, "Alternative", "Culture", "free");
        var user = await SeedPlanningWorldAsync(db, destination, original, alternative);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        var reservation = DayReservation(trip.Id, original, new(10, 30));
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync();
        var request = DayRequest(reservation.Id);
        var response = await CreateService(db).CreatePlanAsync(user,
            request with { GuidedAction = request.GuidedAction! with { BudgetAdjustment = "cheaper" } }, CancellationToken.None);
        Assert.Empty(response.Cards);
        reservation.PlanningKind = ScheduleItemKind.ConfirmedReservation;
        await db.SaveChangesAsync();
        var blocked = await CreateService(db).CreatePlanAsync(user, request, CancellationToken.None);
        Assert.Equal("selection", blocked.MissingContext?.Field);
        var save = await new ItineraryService(db).SaveItineraryItemAsync(user,
            new SaveItineraryItemRequest(alternative.Id, reservation.Date, reservation.StartsAt, null,
                ReplaceReservationId: reservation.Id, ExpectedRecommendationId: original.Id, ExpectedTripId: reservation.TripId), CancellationToken.None);
        Assert.False(save.Saved);
        Assert.Equal(original.Id, (await db.Reservations.SingleAsync()).RecommendationId);
    }

    [Fact]
    public async Task Full_day_excludes_other_days_without_repeating_stops()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var cafe = DayRecommendation(destination, "Cafe", "Food");
        var near = DayRecommendation(destination, "Nearby museum", "Culture");
        near.Latitude += 0.001m;
        var far = DayRecommendation(destination, "Distant museum", "Culture");
        far.Latitude += 0.2m;
        var alreadyUsed = DayRecommendation(destination, "Previous museum", "Culture");
        var lunch = DayRecommendation(destination, "Lunch", "Food");
        var dinner = DayRecommendation(destination, "Dinner", "Food");
        var user = await SeedPlanningWorldAsync(db, destination, cafe, near, far, alreadyUsed, lunch, dinner);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        var previous = DayReservation(trip.Id, alreadyUsed, new(10, 30));
        previous.Date = new DateOnly(2026, 10, 5);
        db.Reservations.Add(previous);
        await db.SaveChangesAsync();
        var response = await CreateService(db).CreatePlanAsync(user, DayRequest(), CancellationToken.None);
        Assert.Equal(5, response.Cards.Count);
        Assert.DoesNotContain(response.Cards, card => card.RecommendationId == alreadyUsed.Id.ToString());
        Assert.Equal(response.Cards.Count, response.Cards.Select(card => card.RecommendationId).Distinct().Count());
    }

    [Fact]
    public async Task Full_day_selection_does_not_depend_on_distance()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var near = DayRecommendation(destination, "Nearby Cafe", "Food");
        var far = DayRecommendation(destination, "Distant Cafe", "Food");
        far.Latitude += 0.2m;
        var museum = DayRecommendation(destination, "Museum", "Culture");
        var user = await SeedPlanningWorldAsync(db, destination, far, near, museum);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        await db.SaveChangesAsync();
        var response = await CreateService(db).CreatePlanAsync(user, DayRequest(), CancellationToken.None);
        var selected = response.Cards.Single(card => card.StartTime == "09:00").RecommendationId;
        near.Latitude += 1m;
        far.Latitude = museum.Latitude;
        await db.SaveChangesAsync();
        var changedCoordinates = await CreateService(db).CreatePlanAsync(user, DayRequest(), CancellationToken.None);
        Assert.Equal(selected, changedCoordinates.Cards.Single(card => card.StartTime == "09:00").RecommendationId);
    }

    [Theory]
    [InlineData("closer", "cheaper", 0.01, "low")]
    [InlineData("farther", "dearer", 0.1, "high")]
    public async Task Batch_replacement_applies_both_reasons_to_every_selected_stop(
        string distance, string budget, decimal offset, string price)
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var cafe = DayRecommendation(destination, "Cafe", "Food");
        var lunch = DayRecommendation(destination, "Lunch", "Food");
        var originals = new[] { DayRecommendation(destination, "Museum", "Culture"), DayRecommendation(destination, "Park", "Nature") };
        foreach (var original in originals) original.Latitude += 0.05m;
        var alternatives = new[] { DayRecommendation(destination, "Gallery", "Culture", price), DayRecommendation(destination, "Garden", "Nature", price) };
        foreach (var alternative in alternatives) alternative.Latitude += offset;
        var user = await SeedPlanningWorldAsync(db, destination, originals.Concat(alternatives).Concat([cafe, lunch]).ToArray());
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        var first = DayReservation(trip.Id, originals[0], new(10, 30));
        var second = DayReservation(trip.Id, originals[1], new(16, 0));
        db.Reservations.AddRange(first, second, DayReservation(trip.Id, cafe, new(9, 0)), DayReservation(trip.Id, lunch, new(13, 0)));
        await db.SaveChangesAsync();
        var request = DayRequest(first.Id, second.Id);
        request = request with { GuidedAction = request.GuidedAction! with { DistanceAdjustment = distance, BudgetAdjustment = budget } };
        var response = await CreateService(db).CreatePlanAsync(user, request, CancellationToken.None);
        Assert.Equal(2, response.Cards.Count);
        Assert.All(response.Cards, card => Assert.Contains(card.RecommendationId, alternatives.Select(item => item.Id.ToString())));
        Assert.Equal(2, response.Cards.Select(card => card.RecommendationId).Distinct().Count());
    }

    [Fact]
    public async Task Full_day_uses_food_when_visits_are_exhausted_and_keeps_morning_slot_on_reload()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var cafe = DayRecommendation(destination, "Cafe", "Food");
        var meals = Enumerable.Range(1, 4).Select(i => DayRecommendation(destination, $"Restaurant {i}", "Food")).ToArray();
        var usedVisit = DayRecommendation(destination, "Museum", "Culture");
        var user = await SeedPlanningWorldAsync(db, destination, meals.Concat([cafe, usedVisit]).ToArray());
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        var previous = DayReservation(trip.Id, usedVisit, new(10, 30));
        previous.Date = new DateOnly(2026, 10, 5);
        db.Reservations.Add(previous);
        await db.SaveChangesAsync();
        var service = CreateService(db);
        var response = await service.CreatePlanAsync(user, DayRequest(), CancellationToken.None);
        Assert.Equal(5, response.Cards.Count);
        Assert.Equal(5, response.Cards.Select(card => card.RecommendationId).Distinct().Count());
        Assert.DoesNotContain(response.Cards, card => card.RecommendationId == usedVisit.Id.ToString());
        foreach (var card in response.Cards)
        {
            var recommendation = meals.Append(cafe).Single(item => item.Id.ToString() == card.RecommendationId);
            db.Reservations.Add(DayReservation(trip.Id, recommendation, TimeOnly.Parse(card.StartTime!)));
        }
        await db.SaveChangesAsync();
        var complete = await service.CreatePlanAsync(user, DayRequest(), CancellationToken.None);
        Assert.Equal("day_plan", complete.Intent);
        Assert.Empty(complete.Cards);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("closer")]
    public async Task Unsaved_day_stop_can_be_replaced_without_saving_or_reusing_other_draft_stops(string? distance)
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var cafe = DayRecommendation(destination, "Cafe", "Food");
        var original = DayRecommendation(destination, "Original", "Culture");
        original.Latitude += 0.08m;
        var alternative = DayRecommendation(destination, "Near alternative", "Culture");
        alternative.Latitude += 0.01m;
        var user = await SeedPlanningWorldAsync(db, destination, cafe, original, alternative);
        if (distance == "closer")
        {
            var lessClose = DayRecommendation(destination, "Also closer, but not nearest", "Culture");
            lessClose.Latitude += 0.04m;
            db.Recommendations.Add(lessClose);
        }
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        await db.SaveChangesAsync();
        var request = DayRequest() with
        {
            GuidedAction = new(GuidedTravelActions.FullDay, "draft-test", original.Id.ToString())
            {
                DraftDayStops = [new(cafe.Id, new(9, 0)), new(original.Id, new(10, 30))],
                DistanceAdjustment = distance
            }
        };

        var response = await CreateService(db).CreatePlanAsync(user, request, CancellationToken.None);

        var card = Assert.Single(response.Cards);
        Assert.Equal(alternative.Id.ToString(), card.RecommendationId);
        Assert.Equal("10:30", card.StartTime);
        Assert.Null(card.ReservationId);
        Assert.Null(card.ReplacesRecommendationId);
        Assert.True(card.DistanceKm < 2);
        Assert.Empty(await db.Reservations.ToListAsync());
    }

    [Fact]
    public async Task Draft_alternative_for_saved_stop_retains_the_original_save_target()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var savedPlace = DayRecommendation(destination, "Saved", "Culture");
        var pending = DayRecommendation(destination, "Pending", "Culture");
        var alternative = DayRecommendation(destination, "Alternative", "Culture");
        var user = await SeedPlanningWorldAsync(db, destination, savedPlace, pending, alternative);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        var saved = DayReservation(trip.Id, savedPlace, new(10, 30));
        db.Reservations.Add(saved);
        await db.SaveChangesAsync();
        var request = DayRequest() with
        {
            GuidedAction = new(GuidedTravelActions.FullDay, "draft-test", pending.Id.ToString())
            {
                DraftDayStops = [new(pending.Id, new(10, 30), saved.Id)]
            }
        };

        var response = await CreateService(db).CreatePlanAsync(user, request, CancellationToken.None);

        var card = Assert.Single(response.Cards);
        Assert.Equal(alternative.Id.ToString(), card.RecommendationId);
        Assert.Equal(saved.Id.ToString(), card.ReservationId);
        Assert.Equal(savedPlace.Id, card.ReplacesRecommendationId);
        Assert.Equal(savedPlace.Id, (await db.Reservations.SingleAsync()).RecommendationId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Draft_changes_reject_inaccessible_catalog_items_and_unknown_saved_targets(bool invalidSavedTarget)
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var original = DayRecommendation(destination, "Original", "Culture");
        var alternative = DayRecommendation(destination, "Alternative", "Culture");
        if (!invalidSavedTarget) original.AccessLevel = ContentAccessLevel.AdminOnly;
        var user = await SeedPlanningWorldAsync(db, destination, original, alternative);
        var count = await db.Reservations.CountAsync();
        var request = DayRequest() with
        {
            GuidedAction = new(GuidedTravelActions.FullDay, "draft-test", original.Id.ToString())
            {
                DraftDayStops = [new(original.Id, new(10, 30), invalidSavedTarget ? Guid.NewGuid() : null)]
            }
        };

        var response = await CreateService(db).CreatePlanAsync(user, request, CancellationToken.None);

        Assert.Empty(response.Cards);
        Assert.Equal("selection", response.MissingContext?.Field);
        Assert.Equal(count, await db.Reservations.CountAsync());
    }

    [Fact]
    public async Task No_closer_draft_alternative_returns_a_message_without_mutating_the_day()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var cafe = DayRecommendation(destination, "Cafe", "Food");
        var original = DayRecommendation(destination, "Original", "Culture");
        var farther = DayRecommendation(destination, "Farther", "Culture");
        farther.Latitude += 0.1m;
        var user = await SeedPlanningWorldAsync(db, destination, cafe, original, farther);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        await db.SaveChangesAsync();
        var request = DayRequest() with
        {
            GuidedAction = new(GuidedTravelActions.FullDay, "draft-test", original.Id.ToString())
            {
                DraftDayStops = [new(cafe.Id, new(9, 0)), new(original.Id, new(10, 30))],
                DistanceAdjustment = "closer"
            }
        };

        var response = await CreateService(db).CreatePlanAsync(user, request, CancellationToken.None);

        Assert.Empty(response.Cards);
        Assert.Contains("No encontré alternativas", response.Message);
        Assert.Empty(await db.Reservations.ToListAsync());
    }

    [Fact]
    public async Task Adaptation_rejects_stale_revision_and_never_selects_confirmed_reservations()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var original = DayRecommendation(destination, "Outdoor walk", "Nature");
        var museum = DayRecommendation(destination, "Indoor museum", "Museum");
        museum.Tags = ["museum", "indoor"];
        var fixedPlace = DayRecommendation(destination, "Booked visit", "Culture");
        var user = await SeedPlanningWorldAsync(db, destination, original, museum, fixedPlace);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        trip.PlanRevision = 7;
        db.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(), AppUserId = user.Id, DestinationId = destination,
            TravelerName = "Other itinerary", StartsOn = trip.StartsOn, EndsOn = trip.EndsOn
        });
        var flexible = DayReservation(trip.Id, original, new(10, 30));
        var confirmed = DayReservation(trip.Id, fixedPlace, new(13, 0));
        confirmed.PlanningKind = ScheduleItemKind.ConfirmedReservation;
        confirmed.Flexibility = ItineraryFlexibility.ConfirmedReservation;
        confirmed.TimePrecision = ItineraryTimePrecision.Exact;
        db.Reservations.AddRange(flexible, confirmed);
        await db.SaveChangesAsync();
        var service = CreateService(db);
        var request = DayRequest() with
        {
            GuidedAction = new(GuidedTravelActions.FullDay, "indoor-adaptation")
            {
                AdaptationReason = "indoors", ExpectedRevision = 7, TripId = trip.Id
            }
        };

        var stale = await service.CreatePlanAsync(user, request with
        {
            GuidedAction = request.GuidedAction! with { ExpectedRevision = 6 }
        }, CancellationToken.None);
        Assert.Equal("stale", stale.MissingContext?.Field);

        var proposal = await service.CreatePlanAsync(user, request, CancellationToken.None);
        Assert.Null(proposal.MissingContext);
        Assert.All(proposal.Cards, card => Assert.Equal(flexible.Id.ToString(), card.ReservationId));
        Assert.DoesNotContain(proposal.Cards, card => card.ReservationId == confirmed.Id.ToString());
        Assert.Contains("reservas confirmadas", proposal.Message);
        Assert.Equal(2, await db.Reservations.CountAsync());
    }

    [Fact]
    public async Task Short_midday_booking_and_saved_afternoon_period_leave_room_for_lunch()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var cafe = DayRecommendation(destination, "Cafe", "Food");
        var museum = DayRecommendation(destination, "Museum", "Culture");
        var lunch = DayRecommendation(destination, "Lunch", "Food");
        var park = DayRecommendation(destination, "Park", "Nature");
        var dinner = DayRecommendation(destination, "Dinner", "Food");
        var user = await SeedPlanningWorldAsync(db, destination, cafe, museum, lunch, park, dinner);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        var day = new TripDayPlan { Id = Guid.NewGuid(), TripId = trip.Id, Date = new(2026, 10, 6) };
        var block = new TripDayBlock { Id = Guid.NewGuid(), TripDayPlanId = day.Id,
            TripDayPlan = day, PeriodKey = "afternoon" };
        var afternoon = DayReservation(trip.Id, park, new(14, 30));
        afternoon.TripDayBlock = block;
        afternoon.TripDayBlockId = block.Id;
        var midday = DayReservation(trip.Id, cafe, new(12, 0));
        midday.TimePrecision = ItineraryTimePrecision.Exact;
        midday.EndsAt = new(12, 45);
        db.Reservations.AddRange(DayReservation(trip.Id, cafe, new(9, 0)),
            DayReservation(trip.Id, museum, new(10, 30)), midday, afternoon,
            DayReservation(trip.Id, dinner, new(19, 30)));
        await db.SaveChangesAsync();
        var response = await CreateService(db).CreatePlanAsync(user, DayRequest(), CancellationToken.None);
        Assert.NotEqual("day_complete", response.Intent);
        var idea = Assert.Single(response.Cards);
        Assert.Equal(lunch.Id.ToString(), idea.RecommendationId);
        Assert.True(idea.IsPeriodOnly);
        Assert.Equal(5, await db.Reservations.CountAsync());
    }

    [Fact]
    public async Task Morning_suggestions_exclude_explicit_cocktail_bars()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var cocktails = DayRecommendation(destination, "Cocktail bar", "Nightlife");
        var user = await SeedPlanningWorldAsync(db, destination, cocktails);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        await db.SaveChangesAsync();
        var response = await CreateService(db).CreatePlanAsync(user, DayRequest(), CancellationToken.None);
        Assert.DoesNotContain(response.Cards, card => card.PeriodKey is "morning" or "midday");
        Assert.Contains(response.Cards, card => card.PeriodKey == "afternoon");
    }

    [Fact]
    public async Task Adaptation_save_rejects_a_changed_itinerary_revision()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var original = DayRecommendation(destination, "Original", "Culture");
        var alternative = DayRecommendation(destination, "Alternative", "Culture");
        var user = await SeedPlanningWorldAsync(db, destination, original, alternative);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        trip.PlanRevision = 4;
        var reservation = DayReservation(trip.Id, original, new(10, 30));
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync();

        var result = await new ItineraryService(db).SaveItineraryItemAsync(user,
            new SaveItineraryItemRequest(alternative.Id, reservation.Date, reservation.StartsAt, null,
                Guid.NewGuid(), ReplaceReservationId: reservation.Id, ExpectedRecommendationId: original.Id,
                ExpectedRevision: 3, ExpectedTripId: trip.Id), CancellationToken.None);
        Assert.False(result.Saved);
        Assert.Contains("itinerario cambió", result.Message);
        Assert.Equal(original.Id, (await db.Reservations.SingleAsync()).RecommendationId);
    }

    [Fact]
    public async Task Late_adaptation_explains_a_conflict_with_fixed_booking()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var original = DayRecommendation(destination, "Original", "Culture");
        var alternative = DayRecommendation(destination, "Alternative", "Culture");
        var fixedPlace = DayRecommendation(destination, "Booking", "Culture");
        var user = await SeedPlanningWorldAsync(db, destination, original, alternative, fixedPlace);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        var flexible = DayReservation(trip.Id, original, new(10, 30));
        var confirmed = DayReservation(trip.Id, fixedPlace, new(11, 0));
        confirmed.PlanningKind = ScheduleItemKind.ConfirmedReservation;
        confirmed.Flexibility = ItineraryFlexibility.ConfirmedReservation;
        confirmed.TimePrecision = ItineraryTimePrecision.Exact;
        db.Reservations.AddRange(flexible, confirmed);
        await db.SaveChangesAsync();

        var response = await CreateService(db).CreatePlanAsync(user, DayRequest() with
        {
            GuidedAction = new(GuidedTravelActions.FullDay, "late-test")
            {
                AdaptationReason = "late", DelayMinutes = 30, ExpectedRevision = trip.PlanRevision, TripId = trip.Id
            }
        }, CancellationToken.None);

        Assert.Empty(response.Cards);
        Assert.Contains("reserva fija", response.Message);
        Assert.Equal(2, await db.Reservations.CountAsync());
    }

    [Fact]
    public async Task Late_adaptation_previews_a_shift_without_saving_it()
    {
        await using var db = CreateDbContext();
        var destination = Guid.NewGuid();
        var original = DayRecommendation(destination, "Original", "Culture");
        var alternative = DayRecommendation(destination, "Alternative", "Culture");
        var user = await SeedPlanningWorldAsync(db, destination, original, alternative);
        db.Reservations.RemoveRange(await db.Reservations.ToListAsync());
        var trip = await db.Trips.SingleAsync();
        var flexible = DayReservation(trip.Id, original, new(10, 30));
        db.Reservations.Add(flexible);
        await db.SaveChangesAsync();

        var response = await CreateService(db).CreatePlanAsync(user, DayRequest() with
        {
            GuidedAction = new(GuidedTravelActions.FullDay, "late-preview")
            {
                AdaptationReason = "late", DelayMinutes = 30, ExpectedRevision = trip.PlanRevision, TripId = trip.Id
            }
        }, CancellationToken.None);

        var card = Assert.Single(response.Cards);
        Assert.Equal("11:00", card.StartTime);
        Assert.Equal(flexible.Id.ToString(), card.ReservationId);
        Assert.Contains("1 reordenadas", response.Message);
        Assert.Equal(new TimeOnly(10, 30), (await db.Reservations.SingleAsync()).StartsAt);
    }

    private static TravelChatRequest DayRequest(params Guid[] selected) => new("Improve day", null, "Tokyo",
        new DateOnly(2026, 10, 6), null, "es-ES",
        new GuidedTravelActionDto(GuidedTravelActions.FullDay, "day-test") { ReplaceReservationIds = selected });

    private static Recommendation DayRecommendation(Guid destination, string title, string category, string price = "medium")
    {
        var recommendation = CreateRecommendation(destination, title, category, $"{title} in Tokyo", 60, price);
        recommendation.Tags = [category.ToLowerInvariant()];
        return recommendation;
    }

    private static Reservation DayReservation(Guid tripId, Recommendation recommendation, TimeOnly time)
    {
        var item = CreateReservation(recommendation.Title, time, "Tokyo");
        item.TripId = tripId;
        item.SourceName = "Travel Assistant";
        item.RecommendationId = recommendation.Id;
        item.Owner = ItineraryItemOwner.Traveler;
        item.TimePrecision = ItineraryTimePrecision.PeriodOnly;
        item.Latitude = recommendation.Latitude;
        item.Longitude = recommendation.Longitude;
        return item;
    }

    private static async Task<AppUser> SeedPlanningWorldAsync(
        TravelCompanionDbContext dbContext,
        Guid destinationId,
        params Recommendation[] recommendations)
    {
        var user = CreateUser(destinationId);
        dbContext.AppUsers.Add(user);
        dbContext.Destinations.Add(new Destination
        {
            Id = destinationId,
            Name = "Japon",
            Slug = "japon",
            Country = "Japan",
            HeroImageUrl = string.Empty,
            ShortDescription = "Demo"
        });
        dbContext.Trips.Add(new Trip
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            DestinationId = destinationId,
            TravelerName = "Demo Traveler",
            StartsOn = new DateOnly(2026, 10, 6),
            EndsOn = new DateOnly(2026, 10, 10),
            Reservations =
            [
                CreateReservation("Museum", new TimeOnly(9, 0), "Tokyo"),
                CreateReservation("Dinner", new TimeOnly(18, 0), "Tokyo")
            ]
        });
        dbContext.Recommendations.AddRange(recommendations);
        await dbContext.SaveChangesAsync();
        return user;
    }

    private static TravelChatService CreateService(
        TravelCompanionDbContext dbContext,
        ITravelAiModelClient? modelClient = null,
        OpenAiTravelOptions? openAiOptions = null,
        TimeProvider? timeProvider = null,
        ILogger<TravelChatService>? logger = null)
    {
        var intentClassifier = new TravelChatIntentClassifier();
        var textProvider = new TravelAssistantTextProvider();
        var preferenceCommandParser = new TravelPreferenceCommandParser(
            new RecommendationTagCatalogService(dbContext));
        var actionPlanner = new TravelAssistantActionPlanner(
            intentClassifier,
            preferenceCommandParser);
        var telemetry = new TravelAssistantTelemetry(
            NullLogger<TravelAssistantTelemetry>.Instance);

        return new TravelChatService(
            dbContext,
            new UserProfileService(dbContext),
            actionPlanner,
            textProvider,
            new TravelAssistantConversationStateService(
                dbContext,
                NullLogger<TravelAssistantConversationStateService>.Instance),
            new TravelChatResponseComposer(textProvider),
            new TravelRecommendationPlanningService(
                dbContext,
                new DeterministicRecommendationRanker()),
            modelClient ?? new FakeTravelAiModelClient(null),
            Microsoft.Extensions.Options.Options.Create(openAiOptions ?? new OpenAiTravelOptions()),
            telemetry,
            logger ?? NullLogger<TravelChatService>.Instance,
            timeProvider);
    }

    private static AppUser CreateUser(Guid destinationId, bool includeProfile = true)
    {
        var userId = Guid.NewGuid();
        var user = new AppUser
        {
            Id = userId,
            Email = "demo@example.test",
            DisplayName = "Demo Traveler",
            Entitlements =
            [
                new UserEntitlement
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    AccessLevel = ContentAccessLevel.Free,
                    DestinationId = destinationId,
                    GrantedAt = DateTimeOffset.UtcNow,
                    Source = "test"
                }
            ]
        };

        if (includeProfile)
        {
            user.TravelPreferenceProfile = new TravelPreferenceProfile
            {
                UserId = userId,
                Interests = ["Food", "Culture", "Coffee"],
                FoodPreferences = ["local food", "snacks"],
                BudgetLevel = "medium",
                TravelPace = "balanced",
                MaxWalkingMinutes = 25
            };
        }

        return user;
    }

    private static Reservation CreateReservation(
        string title,
        TimeOnly startsAt,
        string city,
        DateOnly? date = null)
    {
        return new Reservation
        {
            Id = Guid.NewGuid(),
            Type = ReservationType.Event,
            Date = date ?? new DateOnly(2026, 10, 6),
            StartsAt = startsAt,
            Title = title,
            City = city,
            LocationName = title,
            Address = $"{title} address",
            ConfirmationCode = "CONF",
            Notes = string.Empty
        };
    }

    private static Recommendation CreateRecommendation(
        Guid destinationId,
        string title,
        string category,
        string description,
        int durationMinutes,
        string priceLevel = "medium")
    {
        return new Recommendation
        {
            Id = Guid.NewGuid(),
            DestinationId = destinationId,
            Title = title,
            Category = category,
            Neighborhood = "Chuo, Tokyo",
            Description = description,
            Tags = ["local food"],
            PriceLevel = priceLevel,
            Latitude = 35.665486m,
            Longitude = 139.770667m,
            SuggestedDurationMinutes = durationMinutes,
            Rating = 4.5,
            OpeningHours = "09:00-22:00",
            AccessLevel = ContentAccessLevel.Free
        };
    }

    private sealed class FakeTravelAiModelClient(TravelAiModelResult? result) : ITravelAiModelClient
    {
        public Task<TravelAiModelResult?> CreateStructuredResponseAsync(
            TravelAiModelRequest request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(result);
        }
    }

    private sealed class CapturingTravelAiModelClient : ITravelAiModelClient
    {
        public TravelAiModelRequest? LastRequest { get; private set; }

        public Task<TravelAiModelResult?> CreateStructuredResponseAsync(
            TravelAiModelRequest request,
            CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult<TravelAiModelResult?>(null);
        }
    }

    private sealed class ThrowingTravelAiModelClient : ITravelAiModelClient
    {
        public Task<TravelAiModelResult?> CreateStructuredResponseAsync(
            TravelAiModelRequest request,
            CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("marker-provider", new IOException("marker-provider-detail"));
        }
    }
}
