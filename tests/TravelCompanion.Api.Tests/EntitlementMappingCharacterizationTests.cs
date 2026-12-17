using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Api.Controllers;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed class EntitlementMappingCharacterizationTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Theory]
    [InlineData("empty", ContentAccessLevel.Free, false, true, true)]
    [InlineData("empty", ContentAccessLevel.Paid, true, false, false)]
    [InlineData("expired", ContentAccessLevel.Paid, true, false, false)]
    [InlineData("duplicates", ContentAccessLevel.Paid, true, true, true)]
    [InlineData("duplicates", ContentAccessLevel.Subscription, false, false, false)]
    [InlineData("multiple", ContentAccessLevel.Subscription, false, true, true)]
    [InlineData("multiple", ContentAccessLevel.AdminOnly, true, false, false)]
    // H-04: a destination subscription exposes an unpackaged Paid place in search only.
    [InlineData("multiple", ContentAccessLevel.Paid, false, true, false)]
    public async Task Search_save_and_feedback_preserve_their_access_decisions(
        string grants, ContentAccessLevel level, bool packaged, bool listed, bool allowed)
    {
        await using var factory = new AdminPageFactory();
        using var client = factory.CreateBrowser();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await YukuTripSyncTests.SeedAsync(db);
        var destination = await db.Destinations.SingleAsync();
        var package = new TravelPackage
        {
            Id = Guid.NewGuid(), DestinationId = destination.Id, Name = "Package",
            Slug = "package", Currency = "EUR", Description = ""
        };
        var place = new Recommendation
        {
            Id = Guid.NewGuid(), DestinationId = destination.Id, Title = "Synthetic", Category = "Food",
            Neighborhood = "Center", Description = "Sample", AccessLevel = level,
            Packages = packaged ? [package] : []
        };
        var user = new AppUser { Id = Guid.NewGuid(), Email = "traveler@example.test", DisplayName = "Traveler" };
        var granted = DateTimeOffset.UtcNow.AddDays(-10);
        UserEntitlement Grant(ContentAccessLevel access, Guid? packageId = null, DateTimeOffset? expires = null) =>
            new()
            {
                Id = Guid.NewGuid(), AccessLevel = access, DestinationId = destination.Id,
                TravelPackageId = packageId, GrantedAt = granted, ExpiresAt = expires, Source = "Test"
            };
        user.Entitlements = grants switch
        {
            "empty" => [],
            "expired" => [Grant(ContentAccessLevel.Subscription, package.Id, granted.AddDays(1))],
            "duplicates" => [Grant(ContentAccessLevel.Paid, package.Id), Grant(ContentAccessLevel.Paid, package.Id)],
            "multiple" => [Grant(ContentAccessLevel.Paid, package.Id), Grant(ContentAccessLevel.Subscription, expires: granted.AddYears(1))],
            _ => throw new ArgumentOutOfRangeException(nameof(grants))
        };
        var trip = new Trip
        {
            Id = Guid.NewGuid(), AppUserId = user.Id, DestinationId = destination.Id, TravelerName = user.DisplayName,
            StartsOn = new(2026, 10, 1), EndsOn = new(2026, 10, 3), ExperienceMode = ExperienceMode.SelfServiceBuilder
        };
        var conversation = new TravelChatConversation { Id = Guid.NewGuid().ToString(), UserId = user.Id };
        db.AddRange(user, trip, place, package, conversation, new BuilderAccessGrant
        {
            Id = Guid.NewGuid(), AppUserId = user.Id, DestinationId = destination.Id, TripId = trip.Id
        });
        await db.SaveChangesAsync();
        var (_, token) = await new UserSessionService(db).CreateSessionAsync(user, default, trip.Id, SessionAccessMode.Builder);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var search = await client.PostAsJsonAsync("/api/mobile/places/search", new PlaceSearchRequest(place.Title));
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        RecommendationDto[] expected = listed ? [RecommendationPresentation.ToDto(place)] : [];
        Assert.Equal(JsonSerializer.Serialize(expected, WebJson), await search.Content.ReadAsStringAsync());

        using var save = await client.PostAsJsonAsync("/api/ai/save-itinerary-item",
            new SaveItineraryItemRequest(place.Id, trip.StartsOn, new(10, 0), null, Guid.NewGuid(), ExpectedTripId: trip.Id), WebJson);
        Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.BadRequest, save.StatusCode);
        var saved = await save.Content.ReadFromJsonAsync<SaveItineraryItemResponse>(WebJson);
        Assert.NotNull(saved);
        Assert.Equal(allowed, saved.Saved);
        Assert.Equal(allowed, saved.Item is not null);

        using var feedback = await client.PostAsJsonAsync("/api/ai/feedback",
            new TravelAssistantFeedbackRequest(conversation.Id, place.Id, TravelAssistantFeedbackSignal.Helpful,
                "es", null, null), WebJson);
        Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.BadRequest, feedback.StatusCode);
        var recorded = await feedback.Content.ReadFromJsonAsync<TravelAssistantFeedbackResponse>(WebJson);
        Assert.NotNull(recorded);
        Assert.Equal(allowed, recorded.Accepted);
        Assert.Equal(allowed, await db.Reservations.AnyAsync(row => row.RecommendationId == place.Id));
        Assert.Equal(allowed, await db.TravelAssistantFeedbackItems.AnyAsync(row => row.RecommendationId == place.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Consumers_preserve_every_field_expiry_filter_and_their_existing_order(bool empty)
    {
        var granted = new DateTimeOffset(2025, 1, 1, 9, 0, 0, TimeSpan.FromHours(9));
        var destination = Guid.NewGuid();
        var package = Guid.NewGuid();
        var user = new AppUser { Id = Guid.NewGuid(), Email = "test@example.test", DisplayName = "Viajero 日本" };
        var subscription = new UserEntitlement
        {
            Id = Guid.NewGuid(), AccessLevel = ContentAccessLevel.Subscription, DestinationId = destination,
            TravelPackageId = package, GrantedAt = granted, ExpiresAt = granted.AddYears(100), Source = "Store"
        };
        var paidLater = new UserEntitlement
        {
            Id = Guid.NewGuid(), AccessLevel = ContentAccessLevel.Paid, DestinationId = destination,
            TravelPackageId = package, GrantedAt = granted.AddDays(1), Source = "PIN"
        };
        var paidEarlier = new UserEntitlement
        {
            Id = Guid.NewGuid(), AccessLevel = ContentAccessLevel.Paid, GrantedAt = granted, Source = "Support"
        };
        if (!empty)
        {
            user.Entitlements = [subscription, paidLater, new()
            {
                Id = Guid.NewGuid(), AccessLevel = ContentAccessLevel.AdminOnly,
                GrantedAt = granted.AddYears(-1), ExpiresAt = granted, Source = "Expired"
            }, paidEarlier];
        }

        foreach (var (type, name, sorted) in Consumers)
        {
            var expectedItems = empty ? Array.Empty<UserEntitlement>()
                : sorted ? [paidEarlier, paidLater, subscription] : new[] { subscription, paidLater, paidEarlier };
            var expected = new UserEntitlementsDto(user.Id, user.Email, user.DisplayName,
                empty ? [] : sorted ? [ContentAccessLevel.Paid, ContentAccessLevel.Subscription] : [ContentAccessLevel.Subscription, ContentAccessLevel.Paid],
                empty ? [] : [destination], empty ? [] : [package],
                expectedItems.Select(item => new UserEntitlementDto(item.Id, item.AccessLevel, item.DestinationId,
                    item.TravelPackageId, item.GrantedAt, item.ExpiresAt, item.Source)).ToList());
            var actual = type.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static, [typeof(AppUser)])!
                .Invoke(null, [user]);
            Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
            Assert.Equal(expectedItems.Select(item => item.Id), ((UserEntitlementsDto)actual!).Entitlements.Select(item => item.Id));
        }
    }

    private static readonly (Type Type, string Name, bool Sorted)[] Consumers =
    [
        (typeof(TravelRecommendationPlanningService), "ToEntitlementsDto", false),
        (typeof(TodayRecommendationService), "ToEntitlementsDto", false),
        (typeof(UsersController), "ToDto", true),
        (typeof(MobileController), "ToEntitlementsDto", true)
    ];
}
