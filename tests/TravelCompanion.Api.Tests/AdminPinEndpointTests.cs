using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed class AdminPinEndpointTests
{
    private const string Page = "/admin/reservations";
    private const string SaveTrip = Page + "?handler=SaveTrip";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task Admin_can_issue_six_digits_and_edit_without_replacing_the_pin()
    {
        await using var factory = new AdminPageFactory();
        using var client = factory.CreateBrowser();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await SeedAsync(db);
        await AdminPageFactory.LoginAsync(client);
        var create = await client.GetStringAsync(Page);
        Assert.Contains("data-trip-user-select", create);
        var token = AdminPageFactory.Token(create);

        foreach (var invalid in new[] { "4381", "0000", "43ab19", "43 219", "4382197" })
        {
            using var invalidForm = TripForm(db, invalid, token);
            using var rejected = await client.PostAsync(SaveTrip, invalidForm);
            Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
            Assert.Contains("El PIN debe tener", await rejected.Content.ReadAsStringAsync());
            Assert.False(await db.Trips.AnyAsync());
        }

        const string pin = "438219";
        using var createForm = TripForm(db, pin, token);
        using var created = await client.PostAsync(SaveTrip, createForm);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var trip = await db.Trips.AsNoTracking().SingleAsync();
        Assert.NotNull(trip.AccessPinHash);
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Trip>>();
        Assert.NotEqual(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(trip, trip.AccessPinHash, pin));

        var edit = await client.GetStringAsync($"{Page}?editTripId={trip.Id}");
        Assert.DoesNotContain("data-trip-user-select", edit);
        Assert.Equal(trip.AppUserId.ToString(), AdminPageFactory.InputValue(edit, "TripInput.UserId"));
        using var editForm = TripForm(db, "", AdminPageFactory.Token(edit), trip.Id);
        using var edited = await client.PostAsync(SaveTrip, editForm);
        Assert.Equal(HttpStatusCode.Redirect, edited.StatusCode);
        var saved = await db.Trips.AsNoTracking().SingleAsync();
        Assert.Equal(trip.Id, saved.Id);
        Assert.Equal("Updated traveler", saved.TravelerName);
        Assert.Equal(trip.AccessPinHash, saved.AccessPinHash);
        Assert.Equal(trip.AccessPinUpdatedAt, saved.AccessPinUpdatedAt);
        using var mobile = factory.CreateBrowser();
        await LoginForTripAsync(mobile, pin, saved);

        using var incomplete = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.TripId"] = trip.Id.ToString(),
            ["__RequestVerificationToken"] = token
        });
        using var invalidReservation = await client.PostAsync(Page + "?handler=Save", incomplete);
        var validation = await invalidReservation.Content.ReadAsStringAsync();
        Assert.Contains("El titulo es obligatorio", validation);
        Assert.Contains("La ciudad es obligatoria", validation);
        Assert.False(await db.Reservations.AnyAsync());
    }

    [Fact]
    public async Task Trip_editor_validates_creation_fields_only_when_creating_then_publishes_the_draft()
    {
        await using var factory = new AdminPageFactory();
        using var admin = factory.CreateBrowser();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await YukuTripSyncTests.SeedAsync(db);
        await AdminPageFactory.LoginAsync(admin);
        var token = AdminPageFactory.Token(await admin.GetStringAsync("/admin/trips"));
        var values = new Dictionary<string, string>
        {
            ["CreateInput.TravelerName"] = "",
            ["CreateInput.AccessPin"] = "",
            ["CreateInput.DestinationId"] = db.Destinations.Local.Single().Id.ToString(),
            ["CreateInput.CitySegments[0].City"] = "City",
            ["CreateInput.CitySegments[0].StartsOn"] = "2026-10-01",
            ["CreateInput.CitySegments[0].EndsOn"] = "2026-10-02",
            ["__RequestVerificationToken"] = token
        };
        using var incomplete = new FormUrlEncodedContent(values);
        using var rejected = await admin.PostAsync("/admin/trips?handler=Create", incomplete);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var errors = await rejected.Content.ReadAsStringAsync();
        Assert.Contains("El nombre del cliente es obligatorio", errors);
        Assert.Contains("El PIN es obligatorio", errors);
        Assert.False(await db.Trips.AnyAsync());
        values["CreateInput.TravelerName"] = "Traveler";
        values["CreateInput.AccessPin"] = "438219";
        using var complete = new FormUrlEncodedContent(values);
        using var created = await admin.PostAsync("/admin/trips?handler=Create", complete);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var draft = await db.TripPlanDrafts.AsNoTracking().SingleAsync();
        using var publishForm = PlanForm(draft.TripId, draft.PayloadJson, draft.BasePlanRevision, "", token);
        using var published = await admin.PostAsync("/admin/trips?handler=Publish", publishForm);
        Assert.Equal(HttpStatusCode.Redirect, published.StatusCode);
        var trip = await db.Trips.AsNoTracking().SingleAsync();
        Assert.Equal(draft.PendingAccessPinHash, trip.AccessPinHash);
        Assert.False(await db.TripPlanDrafts.AnyAsync());
    }

    private static FormUrlEncodedContent PlanForm(Guid tripId, string json, int revision, string pin, string token) =>
        new(new Dictionary<string, string>
        {
            ["TripId"] = tripId.ToString(),
            ["DraftJson"] = json,
            ["BasePlanRevision"] = revision.ToString(),
            ["NewAccessPin"] = pin,
            ["__RequestVerificationToken"] = token
        });

    [Theory]
    [InlineData("")]
    [InlineData("438219")]
    [InlineData("438220")]
    [InlineData("438222")]
    public async Task Changing_the_owner_is_rejected_even_when_a_draft_has_a_new_pin(string submittedPin)
    {
        await using var factory = new AdminPageFactory();
        using var admin = factory.CreateBrowser();
        using var mobile = factory.CreateBrowser();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await SeedAsync(db);
        await AdminPageFactory.LoginAsync(admin);
        var token = AdminPageFactory.Token(await admin.GetStringAsync(Page));
        using var createForm = TripForm(db, "438219", token);
        using var created = await admin.PostAsync(SaveTrip, createForm);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var trip = await db.Trips.AsNoTracking().SingleAsync();
        var owner = db.AppUsers.Local.Single();
        var other = new AppUser { Id = Guid.NewGuid(), Email = "other@example.test", DisplayName = "Other" };
        var grant = new BuilderAccessGrant
        {
            Id = Guid.NewGuid(), AppUserId = owner.Id, TripId = trip.Id, DestinationId = trip.DestinationId
        };
        db.AddRange(other, grant);
        await db.SaveChangesAsync();
        var session = await LoginForTripAsync(mobile, "438219", trip);
        var editorService = scope.ServiceProvider.GetRequiredService<TripPlanEditorService>();
        var editor = await editorService.GetEditorAsync(trip.Id);
        Assert.NotNull(editor);
        foreach (var day in editor.Payload.Days) day.City = "City";
        var json = JsonSerializer.Serialize(editor.Payload, JsonOptions);
        using var draftForm = PlanForm(trip.Id, json, trip.PlanRevision, "438220", token);
        using var drafted = await admin.PostAsync("/admin/trips?handler=SaveDraft", draftForm);
        Assert.Equal(HttpStatusCode.Redirect, drafted.StatusCode);
        var before = await db.Trips.AsNoTracking().Include(item => item.PlanDraft).SingleAsync();
        Assert.NotNull(before.PlanDraft?.PendingAccessPinHash);

        using var altered = TripForm(db, submittedPin, token, trip.Id, other.Id);
        using var rejected = await admin.PostAsync(SaveTrip, altered);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var html = await rejected.Content.ReadAsStringAsync();
        Assert.Contains("No se puede cambiar el titular", html);
        Assert.DoesNotContain("data-trip-user-select", html);
        Assert.Equal(owner.Id.ToString(), AdminPageFactory.InputValue(html, "TripInput.UserId"));
        var after = await db.Trips.AsNoTracking().Include(item => item.PlanDraft).SingleAsync();
        Assert.Equal(owner.Id, after.AppUserId);
        Assert.Equal(before.TravelerName, after.TravelerName);
        Assert.Equal(before.PlanRevision, after.PlanRevision);
        Assert.Equal(before.UpdatedAtUtc, after.UpdatedAtUtc);
        Assert.Equal(before.AccessPinHash, after.AccessPinHash);
        Assert.Equal(before.AccessPinUpdatedAt, after.AccessPinUpdatedAt);
        Assert.NotNull(after.PlanDraft);
        Assert.Equal(before.PlanDraft.PendingAccessPinHash, after.PlanDraft.PendingAccessPinHash);
        Assert.Equal(before.PlanDraft.PayloadJson, after.PlanDraft.PayloadJson);
        Assert.Equal(before.PlanDraft.BasePlanRevision, after.PlanDraft.BasePlanRevision);
        Assert.Equal(before.PlanDraft.UpdatedAtUtc, after.PlanDraft.UpdatedAtUtc);
        Assert.Equal(owner.Id, (await db.BuilderAccessGrants.AsNoTracking().SingleAsync()).AppUserId);
        await LoginForTripAsync(mobile, "438219", trip);

        using var publishForm = PlanForm(trip.Id, json, trip.PlanRevision, "", token);
        using var published = await admin.PostAsync("/admin/trips?handler=Publish", publishForm);
        Assert.Equal(HttpStatusCode.Redirect, published.StatusCode);
        var final = await db.Trips.AsNoTracking().Include(item => item.PlanDraft).SingleAsync();
        Assert.Null(final.PlanDraft);
        Assert.Equal(owner.Id, final.AppUserId);
        Assert.Equal(before.PlanRevision + 1, final.PlanRevision);
        Assert.Equal(before.PlanDraft.PendingAccessPinHash, final.AccessPinHash);
        var savedGrant = await db.BuilderAccessGrants.AsNoTracking().SingleAsync();
        Assert.Equal(grant.Id, savedGrant.Id);
        Assert.Equal(owner.Id, savedGrant.AppUserId);
        Assert.Equal(trip.Id, savedGrant.TripId);
        Assert.Equal(grant.Status, savedGrant.Status);
        using var obsolete = await mobile.PostAsJsonAsync("/api/auth/pin-login", new PinLoginRequestDto("438219"));
        Assert.Equal(HttpStatusCode.Unauthorized, obsolete.StatusCode);
        await LoginForTripAsync(mobile, "438220", final);
        mobile.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        var schedule = await mobile.GetFromJsonAsync<TripScheduleDto>("/api/me/schedule", JsonOptions);
        Assert.Equal(trip.Id, schedule?.TripId);
        Assert.Equal(final.PlanRevision, schedule?.Revision);
    }

    [Fact]
    public async Task Failed_edit_does_not_persist_a_partial_pin_or_revision_change()
    {
        var failure = new FailTripSave();
        await using var factory = new AdminPageFactory();
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddDbContext<TravelCompanionDbContext>(options => options.AddInterceptors(failure))));
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await SeedAsync(db);
        await AdminPageFactory.LoginAsync(client);
        var token = AdminPageFactory.Token(await client.GetStringAsync(Page));
        using var create = TripForm(db, "438219", token);
        using var created = await client.PostAsync(SaveTrip, create);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var before = await db.Trips.AsNoTracking().SingleAsync();
        using var edit = TripForm(db, "438222", token, before.Id);
        using var failed = await client.PostAsync(SaveTrip, edit);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.True(failure.Attempted);
        var after = await db.Trips.AsNoTracking().SingleAsync();
        Assert.Equal(before.AppUserId, after.AppUserId);
        Assert.Equal(before.TravelerName, after.TravelerName);
        Assert.Equal(before.AccessPinHash, after.AccessPinHash);
        Assert.Equal(before.AccessPinUpdatedAt, after.AccessPinUpdatedAt);
        Assert.Equal(before.PlanRevision, after.PlanRevision);
    }

    private sealed class FailTripSave : SaveChangesInterceptor
    {
        public bool Attempted { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<Trip>().Any(item => item.State == EntityState.Modified))
            {
                Attempted = true;
                throw new DbUpdateException("Synthetic failure before persistence.");
            }
            return ValueTask.FromResult(result);
        }
    }

    private static async Task<AuthSessionDto> LoginForTripAsync(HttpClient client, string pin, Trip trip)
    {
        using var login = await client.PostAsJsonAsync("/api/auth/pin-login", new PinLoginRequestDto(pin));
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.NotNull(session);
        Assert.Equal(trip.AppUserId, session.UserId);
        Assert.Equal(trip.Id, session.TripId);
        return session;
    }

    [Fact]
    public async Task Admin_post_trims_outside_spaces_and_rejects_all_pin_collisions_before_saving()
    {
        await using var factory = new AdminPageFactory();
        using var client = factory.CreateBrowser();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await SeedAsync(db);
        await AdminPageFactory.LoginAsync(client);
        var token = AdminPageFactory.Token(await client.GetStringAsync(Page));
        Assert.False(await AccessPinAvailability.IsAvailableAsync(db, "0000"));

        using var form = TripForm(db, " 438219 ", token);
        using var created = await client.PostAsync(SaveTrip, form);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var trip = await db.Trips.SingleAsync();
        var hasher = new PasswordHasher<Trip>();
        Assert.NotEqual(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(trip, trip.AccessPinHash!, "438219"));
        trip.PlanDraft = new TripPlanDraft { TripId = trip.Id, PendingAccessPinHash = hasher.HashPassword(trip, "438220") };
        var grant = new BuilderAccessGrant
        {
            Id = Guid.NewGuid(), AppUserId = db.AppUsers.Local.Single().Id, DestinationId = trip.DestinationId
        };
        grant.PinHash = new PasswordHasher<BuilderAccessGrant>().HashPassword(grant, "438221");
        db.BuilderAccessGrants.Add(grant);
        await db.SaveChangesAsync();

        foreach (var collision in new[] { "438219", " 438220 ", "438221" })
        {
            using var duplicate = TripForm(db, collision, token);
            using var rejected = await client.PostAsync(SaveTrip, duplicate);
            Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
            Assert.Contains("El PIN ya pertenece", await rejected.Content.ReadAsStringAsync());
            var unchanged = await db.Trips.AsNoTracking().SingleAsync();
            Assert.Equal(trip.AccessPinHash, unchanged.AccessPinHash);
            Assert.Equal(trip.PlanRevision, unchanged.PlanRevision);
        }
    }

    [Fact]
    public async Task Save_trip_requires_login_and_an_antiforgery_token()
    {
        await using var factory = new AdminPageFactory();
        using var client = factory.CreateBrowser();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await SeedAsync(db);
        using var anonymousForm = TripForm(db, "438219", AdminPageFactory.Token(await client.GetStringAsync("/login")));
        using var anonymous = await client.PostAsync(SaveTrip, anonymousForm);
        Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
        Assert.Equal("/login", anonymous.Headers.Location?.AbsolutePath);

        await AdminPageFactory.LoginAsync(client);
        using var missingToken = TripForm(db, "438219", null);
        using var rejected = await client.PostAsync(SaveTrip, missingToken);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.False(await db.Trips.AnyAsync());
        using var rejectedEdit = await AttemptTransferAsync(db, client, null);
        Assert.Equal(HttpStatusCode.BadRequest, rejectedEdit.StatusCode);
    }

    [Fact]
    public async Task Save_trip_denies_an_authenticated_cookie_without_the_admin_role()
    {
        await using var factory = new AdminPageFactory();
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.PostConfigure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, options =>
            {
                // Distinguish a forbidden cookie from a login challenge without changing the authorization policy.
                options.AccessDeniedPath = "/test-denied";
                options.Events.OnSigningIn = context =>
                {
                    context.Principal = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.Name, "reader"), new Claim(ClaimTypes.Role, "Reader")],
                        CookieAuthenticationDefaults.AuthenticationScheme));
                    return Task.CompletedTask;
                };
            })));
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await SeedAsync(db);
        await AdminPageFactory.LoginAsync(client);
        var token = AdminPageFactory.Token(await client.GetStringAsync("/login"));
        using var form = TripForm(db, "438219", token);
        using var response = await client.PostAsync(SaveTrip, form);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/test-denied", response.Headers.Location?.AbsolutePath);
        Assert.False(await db.Trips.AnyAsync());
        using var deniedEdit = await AttemptTransferAsync(db, client, token);
        Assert.Equal(HttpStatusCode.Redirect, deniedEdit.StatusCode);
        Assert.Equal("/test-denied", deniedEdit.Headers.Location?.AbsolutePath);
    }

    private static async Task<HttpResponseMessage> AttemptTransferAsync(
        TravelCompanionDbContext db, HttpClient client, string? token)
    {
        var owner = db.AppUsers.Local.Single();
        var other = new AppUser { Id = Guid.NewGuid(), Email = "other@example.test", DisplayName = "Other" };
        var trip = new Trip
        {
            Id = Guid.NewGuid(), AppUserId = owner.Id, DestinationId = db.Destinations.Local.Single().Id,
            TravelerName = owner.DisplayName, StartsOn = new(2026, 10, 1), EndsOn = new(2026, 10, 3)
        };
        db.AddRange(other, trip);
        await db.SaveChangesAsync();
        using var form = TripForm(db, "438219", token, trip.Id, other.Id);
        var response = await client.PostAsync(SaveTrip, form);
        Assert.Equal(owner.Id, (await db.Trips.AsNoTracking().SingleAsync()).AppUserId);
        return response;
    }

    private static async Task SeedAsync(TravelCompanionDbContext db)
    {
        db.AppUsers.Add(new AppUser { Id = Guid.NewGuid(), Email = "traveler@example.test", DisplayName = "Traveler" });
        await YukuTripSyncTests.SeedAsync(db);
    }

    private static FormUrlEncodedContent TripForm(TravelCompanionDbContext db, string pin, string? token, Guid? id = null,
        Guid? userId = null)
    {
        var values = new Dictionary<string, string>
        {
            ["TripInput.Id"] = id?.ToString() ?? "",
            ["TripInput.UserId"] = (userId ?? db.AppUsers.Local.Single().Id).ToString(),
            ["TripInput.DestinationId"] = db.Destinations.Local.Single().Id.ToString(),
            ["TripInput.TravelerName"] = id.HasValue ? "Updated traveler" : "Traveler",
            ["TripInput.StartsOn"] = "2026-10-01",
            ["TripInput.EndsOn"] = "2026-10-03",
            ["TripInput.TimeZoneId"] = "Asia/Tokyo",
            ["TripInput.AccessPin"] = pin
        };
        if (token is not null) values["__RequestVerificationToken"] = token;
        return new FormUrlEncodedContent(values);
    }
}
