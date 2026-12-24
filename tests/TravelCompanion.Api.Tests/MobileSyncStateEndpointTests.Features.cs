using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Options;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class MobileSyncStateEndpointTests
{
    private const string FeaturesPage = "/admin/mobile-features";
    private const string SyncState = "/api/mobile/sync-state";

    [Theory]
    [InlineData(false, "/login")]
    [InlineData(true, "/denied")]
    public async Task Feature_settings_require_an_admin_cookie_for_read_and_write(bool reader, string redirect)
    {
        await using var factory = new SyncApiFactory();
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.PostConfigure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, options =>
            {
                options.AccessDeniedPath = "/denied";
                options.Events.OnSigningIn = context =>
                {
                    context.Principal = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.Name, "reader"), new Claim(ClaimTypes.Role, "Reader")],
                        CookieAuthenticationDefaults.AuthenticationScheme));
                    return Task.CompletedTask;
                };
            })));
        using var client = app.CreateClient(new() { AllowAutoRedirect = false });
        if (reader) await AdminPageFactory.LoginAsync(client);
        using var get = await client.GetAsync(FeaturesPage);
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        Assert.Equal(redirect, get.Headers.Location?.AbsolutePath);
        var token = AdminPageFactory.Token(await client.GetStringAsync("/login"));
        using var form = FeatureForm(token, "0", "ShareItinerary");
        using var post = await client.PostAsync(FeaturesPage, form);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal(redirect, post.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task Feature_settings_reject_invalid_forms_and_hide_extras_by_default()
    {
        await using var factory = new AdminPageFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await db.Database.EnsureCreatedAsync();
        using var admin = factory.CreateBrowser();
        await AdminPageFactory.LoginAsync(admin);
        Assert.Contains($"href=\"{FeaturesPage}\"", await admin.GetStringAsync("/admin"));
        var page = await admin.GetStringAsync(FeaturesPage);
        Assert.Equal("0", AdminPageFactory.InputValue(page, "revision"));
        Assert.Equal(8, Regex.Count(page, "name=\"enabled\""));
        Assert.DoesNotContain("checked=", page);
        var token = AdminPageFactory.Token(page);
        foreach (var form in new FormUrlEncodedContent[]
        {
            FeatureForm(null, "0", "ShareItinerary"),
            FeatureForm("wrong-token", "0", "ShareItinerary"),
            FeatureForm(token, "-1", "ShareItinerary"),
            FeatureForm(token, "bad-revision", "ShareItinerary"),
            FeatureForm(token, "0", "Unknown"),
            FeatureForm(token, "0", "calendar"),
            FeatureForm(token, "0", "Calendar", "Calendar"),
            new([new("__RequestVerificationToken", token), new("enabled", "Calendar")]),
            new([new("__RequestVerificationToken", token), new("revision", "0"), new("revision", "0")]),
            new([new("__RequestVerificationToken", token), new("revision", "0"), new("CanEditItinerary", "true")])
        })
        {
            using var invalid = form;
            using var response = await admin.PostAsync(FeaturesPage, invalid);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        Assert.Equal(new MobileFeatureFlagsDto(), (await db.MobileFeatureSettings.SingleAsync()).ToDto());
    }

    [Fact]
    public async Task Feature_choices_toggle_independently_and_preserve_trip_capabilities_and_catalog_versions()
    {
        await using var factory = new SyncApiFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await db.Database.EnsureCreatedAsync();
        var trip = await factory.SeedAsync();
        using var mobile = factory.CreateBrowser();
        mobile.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", trip.Token);
        using var admin = factory.CreateBrowser();
        await AdminPageFactory.LoginAsync(admin);
        var original = await ReadStateAsync(mobile);
        Assert.Equal(new MobileFeatureFlagsDto(), original.Features);
        var choices = new Dictionary<string, MobileFeatureFlagsDto>
        {
            ["PlanNow"] = new(PlanNow: true),
            ["Assistant"] = new(Assistant: true),
            ["Journal"] = new(Journal: true),
            ["Calendar"] = new(Calendar: true),
            ["ShareItinerary"] = new(ShareItinerary: true),
            ["Tomorrow"] = new(Tomorrow: true),
            ["JournalPdf"] = new(JournalPdf: true),
            ["ExpensesCsv"] = new(ExpensesCsv: true)
        };
        var revision = 0L;
        foreach (var (key, flags) in choices)
        {
            var page = await admin.GetStringAsync(FeaturesPage);
            Assert.Contains($"value=\"{key}\"", page);
            await SaveFeaturesAsync(admin, page, key);
            var state = await ReadStateAsync(mobile);
            Assert.Equal(original with { Features = flags with { Revision = ++revision } }, state);
        }
        await SaveFeaturesAsync(admin, await admin.GetStringAsync(FeaturesPage));
        Assert.Equal(original with { Features = new(Revision: ++revision) }, await ReadStateAsync(mobile));
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Feature_migration_enforces_one_row_and_rejects_stale_admin_and_database_edits()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var db = database.Open();
        var initial = await db.MobileFeatureSettings.SingleAsync();
        Assert.Equal(1, initial.Id);
        Assert.Equal(new MobileFeatureFlagsDto(), initial.ToDto());
        await using (var other = database.Open())
        {
            other.MobileFeatureSettings.Add(new MobileFeatureSettings { Id = 2 });
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => other.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.CheckViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
        }

        await using var factory = new AdminPageFactory(database.ConnectionString);
        using var admin = factory.CreateBrowser();
        await AdminPageFactory.LoginAsync(admin);
        var oldPage = await admin.GetStringAsync(FeaturesPage);
        await SaveFeaturesAsync(admin, oldPage, "ShareItinerary");
        initial.Calendar = true;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());

        using var stale = FeatureForm(AdminPageFactory.Token(oldPage), "0", "Calendar");
        using var conflict = await admin.PostAsync(FeaturesPage, stale);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        var current = await conflict.Content.ReadAsStringAsync();
        Assert.Contains("Otra persona", current);
        Assert.Equal("1", AdminPageFactory.InputValue(current, "revision"));
        Assert.Contains("value=\"ShareItinerary\" checked", current);
        Assert.DoesNotContain("value=\"Calendar\" checked", current);
        await SaveFeaturesAsync(admin, current, "ShareItinerary");
        Assert.Equal(new MobileFeatureFlagsDto(ShareItinerary: true, Revision: 1),
            (await db.MobileFeatureSettings.AsNoTracking().SingleAsync()).ToDto());
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Feature_updates_reach_free_and_pin_sessions_after_restart_without_changing_permissions()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using (var db = database.Open())
        {
            db.Destinations.Add(new Destination
            {
                Id = Guid.NewGuid(), Name = "Japan", Slug = "japon", Country = "Japan",
                HeroImageUrl = "", ShortDescription = "Test"
            });
            await db.SaveChangesAsync();
        }
        await using (var first = new AdminPageFactory(database.ConnectionString))
        {
            using var admin = first.CreateBrowser();
            await AdminPageFactory.LoginAsync(admin);
            await SaveFeaturesAsync(admin, await admin.GetStringAsync(FeaturesPage), "ShareItinerary");
        }

        await using var restarted = new AdminPageFactory(database.ConnectionString);
        using var browser = restarted.CreateBrowser();
        await AdminPageFactory.LoginAsync(browser);
        const string access = "/admin/builder-access";
        using var createForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = AdminPageFactory.Token(await browser.GetStringAsync(access)),
            ["Input.CustomerName"] = "Prueba"
        });
        using var created = await browser.PostAsync(access + "?handler=Create", createForm);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var accessPage = await browser.GetStringAsync(access);
        var pin = Regex.Match(accessPage, @"PIN: (\d{6})").Groups[1].Value;
        Assert.NotEmpty(pin);
        using var free = restarted.CreateBrowser();
        using var paid = restarted.CreateBrowser();
        await LoginMobileAsync(free, FreePreviewOptions.ReservedPin);
        await LoginMobileAsync(paid, pin);

        var enabled = new MobileFeatureFlagsDto(ShareItinerary: true, Revision: 1);
        var beforeFree = await ReadStateAsync(free);
        var beforePaid = await ReadStateAsync(paid);
        Assert.Equal(SessionAccessMode.FreeMapPreview, beforeFree.AccessMode);
        Assert.Equal(SessionAccessMode.Builder, beforePaid.AccessMode);
        Assert.False(beforeFree.Capabilities.CanViewFullMap);
        Assert.True(beforePaid.Capabilities.CanViewFullMap);
        Assert.Equal(enabled, beforeFree.Features);
        Assert.Equal(enabled, beforePaid.Features);
        using var denied = await paid.GetAsync(FeaturesPage);
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.Equal("/login", denied.Headers.Location?.AbsolutePath);
        await SaveFeaturesAsync(browser, await browser.GetStringAsync(FeaturesPage));
        Assert.Equal(beforeFree with { Features = new(Revision: 2) }, await ReadStateAsync(free));
        Assert.Equal(beforePaid with { Features = new(Revision: 2) }, await ReadStateAsync(paid));

        await SaveFeaturesAsync(browser, await browser.GetStringAsync(FeaturesPage), "ShareItinerary");
        Assert.Equal(beforePaid with { Features = enabled with { Revision = 3 } }, await ReadStateAsync(paid));
        using var revoke = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = AdminPageFactory.Token(accessPage),
            ["id"] = AdminPageFactory.InputValue(accessPage, "id")
        });
        using var revoked = await browser.PostAsync(access + "?handler=Revoke", revoke);
        Assert.Equal(HttpStatusCode.Redirect, revoked.StatusCode);
        using var expired = await paid.GetAsync(SyncState);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        Assert.Null(expired.Headers.ETag);
        Assert.Equal(beforeFree with { Features = enabled with { Revision = 3 } }, await ReadStateAsync(free));
        await SaveFeaturesAsync(browser, await browser.GetStringAsync(FeaturesPage));
    }

    private static FormUrlEncodedContent FeatureForm(string? token, string revision, params string[] keys)
    {
        List<KeyValuePair<string, string>> fields = [new("revision", revision)];
        if (token is not null) fields.Add(new("__RequestVerificationToken", token));
        foreach (var key in keys) fields.Add(new("enabled", key));
        return new FormUrlEncodedContent(fields);
    }

    private static async Task SaveFeaturesAsync(HttpClient client, string page, params string[] keys)
    {
        using var form = FeatureForm(AdminPageFactory.Token(page), AdminPageFactory.InputValue(page, "revision"), keys);
        using var saved = await client.PostAsync(FeaturesPage, form);
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Equal(FeaturesPage, saved.Headers.Location?.OriginalString);
    }

    private static async Task LoginMobileAsync(HttpClient client, string pin)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/pin-login",
            new PinLoginRequestDto(pin, Guid.NewGuid().ToString("N")));
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.NotNull(session);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
    }

    private static async Task<MobileSyncStateDto> ReadStateAsync(HttpClient client)
    {
        using var changed = await client.GetAsync(SyncState);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.NotNull(changed.Headers.ETag);
        Assert.DoesNotContain(changed.Headers.ETag, client.DefaultRequestHeaders.IfNoneMatch);
        var state = await changed.Content.ReadFromJsonAsync<MobileSyncStateDto>(JsonOptions);
        Assert.NotNull(state);
        client.DefaultRequestHeaders.IfNoneMatch.Clear();
        client.DefaultRequestHeaders.IfNoneMatch.Add(changed.Headers.ETag);
        using var unchanged = await client.GetAsync(SyncState);
        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);
        Assert.Equal(changed.Headers.ETag, unchanged.Headers.ETag);
        Assert.Empty(await unchanged.Content.ReadAsByteArrayAsync());
        return state;
    }
}
