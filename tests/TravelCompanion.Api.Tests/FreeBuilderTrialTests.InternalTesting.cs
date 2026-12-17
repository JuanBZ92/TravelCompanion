using System.Net;
using System.Net.Http.Json;
using Microsoft.ApplicationInsights;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_internal_testing_preserves_demo_and_trip_pin_but_never_activates_external_delivery_or_sales()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var factory = new InternalTestingFactory(database.ConnectionString);
        await factory.SeedAsync();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        Assert.False(services.GetRequiredService<IOptions<StorePurchaseOptions>>().Value.NewPurchasesEnabled);
        Assert.False(services.GetRequiredService<IOptions<ProductFeatureOptions>>().Value.AnalyticsEnabled);
        Assert.False(services.GetRequiredService<IOptions<SmtpOptions>>().Value.Enabled);
        Assert.False(services.GetRequiredService<IOptions<OpenAiTravelOptions>>().Value.Enabled);
        Assert.False(services.GetRequiredService<IOptions<GooglePlacesOptions>>().Value.Enabled);
        Assert.False(services.GetRequiredService<IOptions<GoogleRoutesOptions>>().Value.Enabled);
        Assert.Null(services.GetService<TelemetryClient>());
        Assert.Null(services.GetService<SmtpTransactionalEmailSender>());
        Assert.Null(services.GetService<ResendTransactionalEmailSender>());
        Assert.Empty(services.GetServices<IStoreReceiptVerifier>());
        Assert.Empty(services.GetServices<IStorePurchaseFinalizer>());
        Assert.DoesNotContain(services.GetServices<IHostedService>(), worker => worker is
            StorePurchaseReconciliationWorker or StoreNotificationProcessingWorker or CommerceOperationsMonitoringWorker);

        using var demo = factory.CreateClient();
        var trip = await PrepareTripAsync(demo, "internal-demo");
        var map = await demo.GetFromJsonAsync<FreeMapPreviewDto>("/api/mobile/free-map/tokyo", JsonOptions);
        Assert.Equal(1, map!.UnlockedCount);
        Assert.Equal(1, map.LockedCount);
        var rates = services.GetRequiredService<IExpenseRateService>();
        Assert.Null(await rates.GetAsync("EUR", "JPY", new DateOnly(2026, 1, 1), default));
        var account = await demo.GetFromJsonAsync<TravelerAccountDto>("/api/mobile/account", JsonOptions);
        Assert.Equal(trip, Assert.Single(account!.Trips).TripId);
        var pass = await demo.GetFromJsonAsync<TrialAccessStatusDto>("/api/mobile/pass/status", JsonOptions);
        Assert.True(pass!.IsTrial);
        Assert.Null(pass.PurchaseUrl);
        var offer = await demo.GetFromJsonAsync<PaywallOfferDto>(
            $"/api/mobile/conversion/paywall/{trip}?entryPoint=Map&platform=android", JsonOptions);
        Assert.False(offer!.CanPurchase);

        await using var db = database.Open();
        var intent = new StorePurchaseIntent
        {
            Id = Guid.NewGuid(), TripId = trip, AppUserId = account.UserId, Provider = StoreProvider.Google,
            ProductId = offer.ProductId, OpaqueAccountId = Guid.NewGuid().ToString(), PaywallVariant = offer.Variant,
            CreatedAtUtc = DateTimeOffset.UtcNow, State = PurchaseIntentState.Pending
        };
        const string pin = "284195";
        var personal = new Trip
        {
            Id = Guid.NewGuid(), AppUser = new AppUser { Id = Guid.NewGuid(), Email = "pin@example.test", DisplayName = "Test" },
            DestinationId = await db.Destinations.Select(item => item.Id).SingleAsync(),
            TravelerName = "Test", StartsOn = new(2027, 1, 1), EndsOn = new(2027, 1, 3)
        };
        personal.AccessPinHash = services.GetRequiredService<IPasswordHasher<Trip>>().HashPassword(personal, pin);
        db.AddRange(intent, personal);
        await db.SaveChangesAsync();
        var existing = await demo.GetFromJsonAsync<PurchaseIntentDto>($"/api/mobile/purchases/intents/{intent.Id}", JsonOptions);
        Assert.Equal(intent.Id, existing!.Id);
        using var client = factory.CreateClient();
        using var login = await client.PostAsJsonAsync("/api/auth/pin-login", new PinLoginRequestDto(pin));
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.Equal(SessionAccessMode.Trip, session!.AccessMode);
        Assert.Equal(personal.Id, session.TripId);
        client.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);
        await AssertOwnerAsync(client, session.UserId, personal.Id);

        await BlockedAsync(demo, "mobile/purchases/intents", new CreatePurchaseIntentDto(
            trip, StoreProvider.Google, offer.ProductId, PaywallEntryPoint.Map, offer.Variant));
        await BlockedAsync(demo, $"mobile/purchases/intents/{intent.Id}/cancel", new { });
        await BlockedAsync(demo, "mobile/purchases/verify", new VerifyPurchaseDto(
            intent.Id, "synthetic", StoreEnvironment.Sandbox, "synthetic"));
        await BlockedAsync(client, "mobile/purchases/restore", new { });
        await BlockedAsync(demo, "mobile/pass/redeem", new RedeemTravelPassRequest("4321"));
        await BlockedAsync(demo, "mobile/account/email/code", new RequestEmailCodeDto("test@example.test"));
        await BlockedAsync(demo, "mobile/account/email/verify", new VerifyEmailCodeDto("test@example.test", "123456"));
        using var callbacks = factory.CreateClient();
        await BlockedAsync(callbacks, "providers/store-notifications/apple", new { });
        await BlockedAsync(callbacks, "providers/store-notifications/google", new { });
        db.ChangeTracker.Clear();
        Assert.Equal(PurchaseIntentState.Pending, (await db.StorePurchaseIntents.SingleAsync()).State);
        Assert.False(await db.StorePurchaseTransactions.AnyAsync());
        Assert.False(await db.StoreNotificationReceipts.AnyAsync());
        Assert.False(await db.EmailVerificationChallenges.AnyAsync());
        Assert.True((await db.BuilderAccessGrants.SingleAsync(grant => grant.TripId == trip)).IsTrial);

        static async Task BlockedAsync<T>(HttpClient client, string path, T request)
        {
            using var response = await client.PostAsJsonAsync("/api/" + path, request, JsonOptions);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    private sealed class InternalTestingFactory(string? connection, bool plannerCatalog = false, bool betaCatalog = false)
        : TrialApiFactory(connection)
    {
        protected override IHost CreateHost(IHostBuilder builder)
        {
            // Host configuration reaches the entry point before service registration, without process-wide changes.
            builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["InternalTesting:Enabled"] = "true",
                ["InternalTesting:PlannerCatalog"] = plannerCatalog.ToString(),
                ["InternalTesting:BetaCatalog"] = betaCatalog.ToString(),
                ["StorePurchases:NewPurchasesEnabled"] = "true",
                ["FreePreview:PurchaseUrl"] = "https://example.invalid/checkout",
                ["ProductFeatures:AnalyticsEnabled"] = "true",
                ["ProductFeatures:PaywallEnabled"] = "true",
                ["TransactionalEmail:Provider"] = "Resend",
                ["Smtp:Enabled"] = "true",
                ["OpenAI:Enabled"] = "true",
                ["GooglePlaces:Enabled"] = "true",
                ["GoogleRoutes:Enabled"] = "true",
                ["ApplicationInsights:ConnectionString"] = "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=http://127.0.0.1:1/"
            }));
            return base.CreateHost(builder);
        }

    }
}
