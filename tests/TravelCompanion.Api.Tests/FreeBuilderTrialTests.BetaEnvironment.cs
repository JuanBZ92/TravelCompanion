using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    private const string BetaKey = "InternalTesting:BetaPins:";
    private static readonly string[] BetaAliases = ["V7", "V14", "V21", "Control"];

    private static IConfigurationRoot BetaConfiguration()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["InternalTesting:Enabled"] = "true";
        config["urls"] = "http://127.0.0.1:5289";
        var pins = new HashSet<string>();
        foreach (var alias in BetaAliases)
        {
            string value;
            do
            {
                value = RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString(CultureInfo.InvariantCulture);
            } while (!pins.Add(value));
            config[BetaKey + alias] = value;
        }
        return config;
    }

    private static async Task SeedBetaAsync(IServiceProvider services, IConfiguration config)
    {
        var db = services.GetRequiredService<TravelCompanionDbContext>();
        await DatabaseSeeder.SeedAsync(db, services.GetRequiredService<IPasswordHasher<AppUser>>());
        await InternalBetaAccounts.SeedAsync(db, services.GetRequiredService<IPasswordHasher<BuilderAccessGrant>>(),
            config, "InternalReview");
    }

    private static async Task<AuthSessionDto> SignInBetaAsync(HttpClient client, IConfiguration config, string alias)
    {
        client.DefaultRequestHeaders.Authorization = null;
        using var login = await client.PostAsJsonAsync("/api/auth/pin-login",
            new PinLoginRequestDto(config[BetaKey + alias]!, Guid.NewGuid().ToString("N"), SupportsPersistentFree: true),
            JsonOptions);
        login.EnsureSuccessStatusCode();
        var access = await login.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.Equal(SessionAccessMode.Builder, access!.AccessMode);
        Assert.Equal($"QA {alias}", access.DisplayName);
        Assert.True(access.Capabilities!.CanViewFullMap);
        Assert.True(access.Capabilities.CanEditItinerary);
        client.DefaultRequestHeaders.Authorization = new("Bearer", access.Token);
        return access;
    }

    [Fact]
    public async Task Beta_environment_scopes_four_active_owners_and_keeps_free_markers_restricted()
    {
        await using var host = new InternalTestingFactory(null, betaCatalog: true);
        using var scope = host.Services.CreateScope();
        var config = BetaConfiguration();
        await SeedBetaAsync(scope.ServiceProvider, config);
        using var client = host.CreateClient();
        var free = await LoginAsync(client, "beta-free");
        Assert.Equal(SessionAccessMode.FreeMapPreview, free.AccessMode);
        Assert.False(free.Capabilities!.CanViewFullMap);
        client.DefaultRequestHeaders.Authorization = new("Bearer", free.Token);
        foreach (var (city, freeCount, count) in new[] { ("tokyo", 2, 66), ("kyoto", 2, 65), ("osaka", 0, 65) })
        {
            var map = await client.GetFromJsonAsync<FreeMapPreviewDto>($"/api/mobile/free-map/{city}", JsonOptions);
            Assert.Equal(freeCount, map!.UnlockedCount);
            Assert.Equal(count - freeCount, map.LockedCount);
            Assert.All(map.Markers, item =>
                Assert.Equal(item.Access == FreeMapMarkerAccess.Unlocked, item.Recommendation is not null));
        }

        var owners = new HashSet<Guid> { free.UserId };
        foreach (var alias in BetaAliases)
        {
            var paid = await SignInBetaAsync(client, config, alias);
            Assert.True(owners.Add(paid.UserId));
            Assert.True(paid.Capabilities!.RequiresTripSetup);
            Assert.Null(paid.TripId);
        }
    }

    [Fact]
    public async Task Beta_provisioning_is_opt_in_atomic_and_cannot_reactivate_or_overwrite_a_grant()
    {
        await using var host = new InternalTestingFactory(null);
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<BuilderAccessGrant>>();
        await SeedBetaAsync(scope.ServiceProvider, new ConfigurationBuilder().Build());
        Assert.Empty(await db.BuilderAccessGrants.ToListAsync());
        var config = BetaConfiguration();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            InternalBetaAccounts.SeedAsync(db, hasher, config, "Production"));
        foreach (var (key, value) in new[]
        {
            ("InternalTesting:Enabled", "false"), ("urls", "http://0.0.0.0:5289"),
            ("urls", "http://localhost:5289;https://example.invalid"), ("urls", ""),
            ("urls", "http://example.invalid@localhost:5289"),
            ("Kestrel:Endpoints:Public:Url", "https://example.invalid"),
            (BetaKey + "V21", "")
        })
        {
            var invalid = BetaConfiguration();
            invalid[key] = value;
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                InternalBetaAccounts.SeedAsync(db, hasher, invalid, "InternalReview"));
        }
        foreach (var conflictingKey in new[] { BetaKey + "V14", "FreePreview:Pin", "BuilderDemo:Pin" })
        {
            var invalid = BetaConfiguration();
            invalid["BuilderDemo:Enabled"] = "true";
            invalid[conflictingKey] = invalid[BetaKey + "Control"];
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                InternalBetaAccounts.SeedAsync(db, hasher, invalid, "InternalReview"));
        }
        Assert.Empty(db.BuilderAccessGrants.Local);
        await InternalBetaAccounts.SeedAsync(db, hasher, config, "InternalReview");
        var grants = await db.BuilderAccessGrants.OrderBy(g => g.OrderReference).ToArrayAsync();
        Assert.Equal(4, grants.Length);
        grants[0].RevokedAtUtc = DateTimeOffset.UtcNow;
        grants[1].ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();
        await InternalBetaAccounts.SeedAsync(db, hasher, config, "InternalReview");
        var restored = await db.BuilderAccessGrants.AsNoTracking().OrderBy(g => g.OrderReference).ToArrayAsync();
        Assert.Equal(grants.Select(g => g.Id), restored.Select(g => g.Id));
        Assert.Equal(TrialAccessState.Revoked, AccessGrantPolicy.ResolveState(restored[0], DateTimeOffset.UtcNow));
        Assert.Equal(TrialAccessState.Expired, AccessGrantPolicy.ResolveState(restored[1], DateTimeOffset.UtcNow));
        Assert.Equal(SessionAccessMode.BuilderReadOnly, AccessGrantPolicy.ResolveSessionMode(restored[1], DateTimeOffset.UtcNow));
        (config[BetaKey + "V14"], config[BetaKey + "V21"]) = (config[BetaKey + "V21"], config[BetaKey + "V14"]);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            InternalBetaAccounts.SeedAsync(db, hasher, config, "InternalReview"));
    }

    [Fact]
    public async Task Beta_catalog_has_versioned_locations_bases_and_alternatives_without_changing_original_profiles()
    {
        var config = BetaConfiguration();
        var original = await new InternalTestPlaces(config).ReadAsync(default);
        Assert.Equal(3, original.Items.Count);
        config["InternalTesting:PlannerCatalog"] = "true";
        var planner = await new InternalTestPlaces(config).ReadAsync(default);
        Assert.Equal(123, planner.Items.Count);
        Assert.DoesNotContain(planner.Items, item => item.City == "Osaka");
        config["InternalTesting:BetaCatalog"] = "true";
        var beta = await new InternalTestPlaces(config).ReadAsync(default);
        Assert.Equal(196, beta.Items.Count);
        Assert.Equal(4961588251298677077L, beta.Version);
        Assert.Equal(beta.Version, (await new InternalTestPlaces(config).ReadAsync(default)).Version);
        Assert.Equal(196, beta.Items.Select(item => PlaceSelection.IdFor(item.GooglePlaceId)).Distinct().Count());
        Assert.Equal(196, beta.Items.Select(item => (item.Lat, item.Lng)).Distinct().Count());
        Assert.Equal(["Kamo QA", "Namba QA", "Sakura QA", "Ueno QA"],
            beta.Items.Where(i => i.Kind == "hotel").Select(i => i.Name).Order());
        Assert.Equal([Guid.Parse("87efb049-d026-8cc2-ae0e-cd48ee99ba06"), Guid.Parse("88b40e81-9b25-893b-9feb-e80ff0a7b993")],
            beta.Items.Where(i => i.Name == "Mirador QA").Select(i => PlaceSelection.IdFor(i.GooglePlaceId)));
        Assert.DoesNotContain(beta.Items, i => i.Name.Contains("Fuera del catálogo QA"));
        foreach (var city in new[] { "Tokyo", "Kyoto", "Osaka" })
        {
            var zones = beta.Items.Where(i => i.City == city).GroupBy(i => i.Zone).ToList();
            Assert.Equal(2, zones.Count);
            foreach (var zone in zones)
            {
                Assert.Equal(16, zone.Count(i => i.Kind == "place"));
                Assert.Equal(16, zone.Count(i => i.Kind == "restaurant"));
                Assert.Equal(city == "Osaka" ? 0 : 1, zone.Count(i => i.Free));
            }
        }
        config["InternalTesting:Enabled"] = "false";
        Assert.Equal(original.Version, (await new InternalTestPlaces(config).ReadAsync(default)).Version);
    }
}
