using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    [Theory]
    [InlineData(TrialAccessState.Editing)]
    [InlineData(TrialAccessState.ReadOnly)]
    [InlineData(TrialAccessState.Expired)]
    [InlineData(TrialAccessState.Revoked)]
    public async Task Mixed_account_uses_only_the_selected_trip_for_catalog_feedback_and_writes(TrialAccessState state)
    {
        await using var factory = new TrialApiFactory();
        using var owner = factory.CreateClient();
        var trips = await CreateMixedAccountAsync(factory, owner, state);
        using var other = factory.CreateClient();
        await PrepareTripAsync(other, "unrelated");
        using var forbidden = await other.PostAsJsonAsync("/api/mobile/account/select-trip", new SelectAccountTripDto(trips.Paid));
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);

        var paid = await SelectAsync(owner, trips.Paid);
        Assert.Equal(SessionAccessMode.Builder, paid.AccessMode);
        Assert.True(paid.Capabilities!.CanEditItinerary);
        await AssertCatalogAsync(owner, trips, restricted: false);
        await AssertSaveAsync(owner, trips.Paid, trips.Outside, trips.Date.AddDays(3), HttpStatusCode.OK);

        var trial = await SelectAsync(owner, trips.Free);
        Assert.Equal(SessionAccessMode.FreeMapPreview, trial.AccessMode);
        Assert.Equal(state, trial.TrialAccess!.State);
        var current = await owner.GetFromJsonAsync<MobileSyncStateDto>("/api/mobile/sync-state", JsonOptions);
        Assert.Equal(state, current!.TrialAccess!.State);
        Assert.Equal(state == TrialAccessState.Editing, current.Capabilities.CanEditItinerary);
        var hidden = state is TrialAccessState.Expired or TrialAccessState.Revoked;
        await AssertCatalogAsync(owner, trips, restricted: true, hidden);
        if (hidden)
        {
            Assert.Null(current.TripId);
            var bootstrap = await owner.GetFromJsonAsync<MobileBootstrapDto>("/api/mobile/bootstrap", JsonOptions);
            Assert.Null(bootstrap!.Schedule);
        }
        if (state == TrialAccessState.Editing)
        {
            await AssertSaveAsync(owner, trips.Free, trips.Outside, trips.Date, HttpStatusCode.BadRequest);
            await AssertSaveAsync(owner, trips.Free, trips.Inside, trips.Date.AddDays(3), HttpStatusCode.BadRequest);
            await AssertSaveAsync(owner, trips.Free, trips.Inside, trips.Date, HttpStatusCode.OK);
        }
        else await AssertSaveAsync(owner, trips.Free, trips.Inside, trips.Date, HttpStatusCode.PaymentRequired);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var saved = await db.Reservations.Where(item => item.RecommendationId == trips.Outside).SingleAsync();
        Assert.Equal(trips.Paid, saved.TripId);
        Assert.Single(await db.TravelAssistantFeedbackItems.Where(row => row.RecommendationId == trips.Outside).ToListAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Mixed_account_losing_the_paid_pass_restricts_the_open_session_even_without_an_active_trial(bool revoked)
    {
        await using var factory = new TrialApiFactory();
        using var owner = factory.CreateClient();
        var trips = await CreateMixedAccountAsync(factory, owner, TrialAccessState.Revoked);
        await SelectAsync(owner, trips.Paid);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var pass = await db.BuilderAccessGrants.SingleAsync(grant => grant.TripId == trips.Paid);
        if (revoked) pass.RevokedAtUtc = DateTimeOffset.UtcNow;
        else pass.ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();

        var state = await owner.GetFromJsonAsync<MobileSyncStateDto>("/api/mobile/sync-state", JsonOptions);
        Assert.Equal(SessionAccessMode.BuilderReadOnly, state!.AccessMode);
        Assert.False(state.Capabilities.CanEditItinerary);
        await AssertCatalogAsync(owner, trips, restricted: true);
        await AssertSaveAsync(owner, trips.Paid, trips.Inside, trips.Date, HttpStatusCode.Forbidden);
        Assert.False(await db.Reservations.AnyAsync(row => row.TripId == trips.Paid));
    }

    [Fact]
    public async Task Mixed_account_reentry_does_not_restore_edits_from_a_newer_trial_on_another_trip()
    {
        await using var factory = new TrialApiFactory();
        using var owner = factory.CreateClient();
        var trips = await CreateMixedAccountAsync(factory, owner, TrialAccessState.ReadOnly);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var original = await db.BuilderAccessGrants.SingleAsync(grant => grant.TripId == trips.Free);
        // Linking another preview to the same account can leave more than one trial.
        var newer = new Trip
        {
            Id = Guid.NewGuid(), DestinationId = original.DestinationId, AppUserId = original.AppUserId,
            TravelerName = "Newer", StartsOn = trips.Date, EndsOn = trips.Date.AddDays(1),
            ExperienceMode = ExperienceMode.SelfServiceBuilder
        };
        db.AddRange(newer, new BuilderAccessGrant
        {
            Id = Guid.NewGuid(), TripId = newer.Id, AppUserId = original.AppUserId,
            DestinationId = original.DestinationId, IsTrial = true, CreatedAtUtc = original.CreatedAtUtc.AddSeconds(1),
            TrialEditingStartedAtUtc = DateTimeOffset.UtcNow, TrialEditingExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(10)
        });
        await db.SaveChangesAsync();
        await SelectAsync(owner, trips.Free);
        var state = await owner.GetFromJsonAsync<MobileSyncStateDto>("/api/mobile/sync-state", JsonOptions);
        Assert.Equal(TrialAccessState.ReadOnly, state!.TrialAccess!.State);
        Assert.False(state.Capabilities.CanEditItinerary);
        await AssertSaveAsync(owner, trips.Free, trips.Inside, trips.Date, HttpStatusCode.PaymentRequired);
        await SelectAsync(owner, newer.Id);
        await AssertSaveAsync(owner, newer.Id, trips.Inside, trips.Date, HttpStatusCode.OK);
        Assert.Equal(newer.Id, (await db.Reservations.SingleAsync()).TripId);
    }

    private sealed record MixedTrips(Guid Free, Guid Paid, DateOnly Date, string Conversation, Guid Inside, Guid Outside);

    private static async Task<MixedTrips> CreateMixedAccountAsync(TrialApiFactory factory, HttpClient owner,
        TrialAccessState state)
    {
        var places = await factory.SeedAsync();
        var free = await PrepareTripAsync(owner, "mixed");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var trial = await db.BuilderAccessGrants.Include(grant => grant.Trip).SingleAsync(grant => grant.TripId == free);
        // Builder setup disables suggestions by default. Enable a period to exercise catalog filtering.
        var firstBlock = await db.TripDayBlocks.Where(block => block.TripDayPlan!.TripId == free)
            .OrderBy(block => block.TripDayPlan!.Date).ThenBy(block => block.SortOrder).FirstAsync();
        firstBlock.AutofillEnabled = true;
        if (state is TrialAccessState.ReadOnly or TrialAccessState.Expired)
            trial.TrialEditingExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(-2);
        if (state == TrialAccessState.Expired) trial.TrialDraftExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(-1);
        if (state == TrialAccessState.Revoked) trial.RevokedAtUtc = DateTimeOffset.UtcNow;
        var paid = new Trip
        {
            Id = Guid.NewGuid(), DestinationId = trial.DestinationId, AppUserId = trial.AppUserId,
            TravelerName = "Mixed", StartsOn = trial.Trip!.StartsOn, EndsOn = trial.Trip.EndsOn,
            ExperienceMode = ExperienceMode.SelfServiceBuilder
        };
        var conversation = new TravelChatConversation { Id = Guid.NewGuid().ToString("N"), UserId = trial.AppUserId };
        db.AddRange(conversation, paid, new BuilderAccessGrant
        {
            Id = Guid.NewGuid(), TripId = paid.Id, AppUserId = trial.AppUserId, DestinationId = trial.DestinationId
        });
        await db.SaveChangesAsync();
        return new(free, paid.Id, paid.StartsOn, conversation.Id, places.InsideRecommendationId, places.OutsideRecommendationId);
    }

    private static async Task<AuthSessionDto> SelectAsync(HttpClient client, Guid trip)
    {
        using var response = await client.PostAsJsonAsync("/api/mobile/account/select-trip", new SelectAccountTripDto(trip));
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.Equal(trip, session!.TripId);
        client.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);
        return session;
    }

    private static async Task AssertCatalogAsync(HttpClient client, MixedTrips trips, bool restricted, bool hidden = false)
    {
        using var detail = await client.GetAsync($"/api/mobile/recommendations/{trips.Outside}");
        Assert.Equal(restricted ? HttpStatusCode.NotFound : HttpStatusCode.OK, detail.StatusCode);
        using var today = await client.GetAsync($"/api/mobile/today?date={trips.Date:yyyy-MM-dd}");
        if (hidden) Assert.Equal(HttpStatusCode.NotFound, today.StatusCode);
        else
        {
            today.EnsureSuccessStatusCode();
            var day = await today.Content.ReadFromJsonAsync<TodayDto>(JsonOptions);
            var ids = day!.Sections.SelectMany(section => section.Recommendations).Select(item => item.Recommendation.Id).ToArray();
            Assert.Contains(trips.Inside, ids);
            if (restricted) Assert.DoesNotContain(trips.Outside, ids);
            else Assert.Contains(trips.Outside, ids);
        }
        using var feedback = await client.PostAsJsonAsync("/api/ai/feedback",
            new TravelAssistantFeedbackRequest(trips.Conversation, trips.Outside, TravelAssistantFeedbackSignal.Helpful,
                "es", null, null), JsonOptions);
        Assert.Equal(restricted ? HttpStatusCode.BadRequest : HttpStatusCode.OK, feedback.StatusCode);
    }

    private static async Task AssertSaveAsync(HttpClient client, Guid trip, Guid place, DateOnly date, HttpStatusCode status)
    {
        using var response = await client.PostAsJsonAsync("/api/ai/save-itinerary-item",
            new SaveItineraryItemRequest(place, date, new(10, 0), null, Guid.NewGuid(), ExpectedTripId: trip), JsonOptions);
        Assert.Equal(status, response.StatusCode);
    }
}
