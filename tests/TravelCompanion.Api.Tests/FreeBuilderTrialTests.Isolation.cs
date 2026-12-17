using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    [Fact]
    public async Task Free_installation_validation_is_independent_of_personal_pin_login()
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var client = factory.CreateClient();
        await AssertInvalidInstallationsAsync(client, factory);
        using var personal = await client.PostAsJsonAsync("/api/auth/pin-login", new PinLoginRequestDto("4321"));
        personal.EnsureSuccessStatusCode();
        var pass = await personal.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.Equal(SessionAccessMode.Builder, pass!.AccessMode);
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_free_installations_are_isolated_through_link_recovery_and_deletion()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        var sender = new AccountEmailSender();
        await using var factory = new TrialApiFactory(database.ConnectionString, emailSender: sender);
        await factory.SeedAsync();
        using (var invalid = factory.CreateClient()) await AssertInvalidInstallationsAsync(invalid, factory);
        // Login is rate limited per server. Exercise the lifecycle in a second host over the same database.
        await using var app = new TrialApiFactory(database.ConnectionString, emailSender: sender);
        using var first = app.CreateClient();
        using var second = app.CreateClient();
        var firstTrip = await PrepareTripAsync(first, "installation-a");
        var secondTrip = await PrepareTripAsync(second, "installation-b");
        var a = await LoginAsync(first, "installation-a");
        var b = await LoginAsync(second, "installation-b");
        Assert.NotEqual(a.UserId, b.UserId);
        Assert.NotEqual(firstTrip, secondTrip);
        Assert.Equal(firstTrip, a.TripId);
        Assert.Equal(secondTrip, b.TripId);
        first.DefaultRequestHeaders.Authorization = new("Bearer", a.Token);
        second.DefaultRequestHeaders.Authorization = new("Bearer", b.Token);
        await AssertOwnerAsync(first, a.UserId, firstTrip);
        await AssertOwnerAsync(second, b.UserId, secondTrip);

        const string address = "installation-a@example.test";
        const string codePath = "/api/mobile/account/email/code";
        const string verifyPath = "/api/mobile/account/email/verify";
        var request = new RequestEmailCodeDto(address);
        using var challenge = await first.PostAsJsonAsync(codePath, request);
        challenge.EnsureSuccessStatusCode();
        var code = new VerifyEmailCodeDto(address, sender.Code!);
        using var confirmed = await first.PostAsJsonAsync(verifyPath, code);
        confirmed.EnsureSuccessStatusCode();
        var linked = await confirmed.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.Equal(a.UserId, linked!.UserId);
        Assert.Equal(firstTrip, linked.TripId);
        using var recovery = app.CreateClient();
        using var replay = await recovery.PostAsJsonAsync(verifyPath, code);
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);

        // The installation alone cannot recover the verified account.
        var unlinked = await LoginAsync(first, "installation-a");
        Assert.NotEqual(a.UserId, unlinked.UserId);
        Assert.NotEqual(b.UserId, unlinked.UserId);
        Assert.Null(unlinked.TripId);
        first.DefaultRequestHeaders.Authorization = new("Bearer", unlinked.Token);
        await AssertOwnerAsync(first, unlinked.UserId, null);
        using var again = await recovery.PostAsJsonAsync(codePath, request);
        again.EnsureSuccessStatusCode();
        using var verified = await recovery.PostAsJsonAsync(verifyPath, new VerifyEmailCodeDto(address, sender.Code!));
        verified.EnsureSuccessStatusCode();
        var restored = await verified.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.Equal(a.UserId, restored!.UserId);
        recovery.DefaultRequestHeaders.Authorization = new("Bearer", restored.Token);
        await AssertOwnerAsync(recovery, a.UserId, firstTrip);
        using var deleted = await recovery.DeleteAsync("/api/mobile/account");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var revoked = await recovery.GetAsync("/api/mobile/account");
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        await AssertOwnerAsync(second, b.UserId, secondTrip);
        await AssertOwnerAsync(first, unlinked.UserId, null);
        using var removed = await first.DeleteAsync("/api/mobile/account");
        removed.EnsureSuccessStatusCode();
        var fresh = await LoginAsync(first, "installation-a");
        Assert.NotEqual(unlinked.UserId, fresh.UserId);
        Assert.NotEqual(a.UserId, fresh.UserId);
        Assert.Null(fresh.TripId);
        await using var read = database.Open();
        Assert.False(await read.AppUsers.AnyAsync(user => user.Email == FreePreviewAccountService.AccountEmail));
        Assert.True(await read.Trips.AnyAsync(trip => trip.Id == secondTrip && trip.AppUserId == b.UserId));
    }

    [Fact]
    public async Task Free_installation_login_does_not_restore_the_former_shared_identity()
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var former = new AppUser
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            Email = FreePreviewAccountService.AccountEmail, DisplayName = "Former preview"
        };
        db.AppUsers.Add(former);
        var (_, oldToken) = await new UserSessionService(db).CreateSessionAsync(
            former, accessMode: SessionAccessMode.FreeMapPreview);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", oldToken);
        using var account = await client.GetAsync("/api/mobile/account");
        Assert.Equal(HttpStatusCode.Unauthorized, account.StatusCode);
        var first = await LoginAsync(client, "installation");
        var second = await LoginAsync(client, "installation");
        Assert.NotEqual(former.Id, first.UserId);
        Assert.Equal(first.UserId, second.UserId);
    }

    private static async Task AssertOwnerAsync(HttpClient client, Guid owner, Guid? trip)
    {
        var account = await client.GetFromJsonAsync<TravelerAccountDto>("/api/mobile/account", JsonOptions);
        Assert.Equal(owner, account!.UserId);
        if (trip.HasValue) Assert.Equal(trip.Value, Assert.Single(account.Trips).TripId);
        else Assert.Empty(account.Trips);
    }

    private static async Task AssertInvalidInstallationsAsync(HttpClient client, TrialApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var users = await db.AppUsers.CountAsync();
        var grants = await db.BuilderAccessGrants.CountAsync();
        foreach (var id in new[] { null, " ", "invalid", Guid.Empty.ToString("N"), new string('z', 32) })
        {
            using var invalid = await client.PostAsJsonAsync("/api/auth/pin-login",
                id is null ? new { pin = "0000" } : (object)new PinLoginRequestDto("0000", id));
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        Assert.Equal(users, await db.AppUsers.CountAsync());
        Assert.Equal(grants, await db.BuilderAccessGrants.CountAsync());
        Assert.False(await db.AppUserSessions.AnyAsync());
    }

    [Theory]
    [InlineData(FreeAccessPolicy.TimedTrial)]
    [InlineData(FreeAccessPolicy.PersistentFree)]
    public async Task Free_guard_limits_trip_sync_to_preparation_for_the_selected_unarchived_trip(FreeAccessPolicy policy)
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var owner = factory.CreateClient();
        using var other = factory.CreateClient();
        var selected = await PrepareTripAsync(owner, "selected");
        var foreign = await PrepareTripAsync(other, "foreign");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var grant = await db.BuilderAccessGrants.SingleAsync(item => item.TripId == selected);
        grant.FreePolicy = policy;
        await db.SaveChangesAsync();

        await AssertFreeRoutesAsync(owner, selected, HttpStatusCode.OK);
        await AssertFreeRoutesAsync(owner, foreign, HttpStatusCode.Unauthorized);
        using var archived = await owner.PostAsync($"/api/mobile/account/trips/{selected}/archive", null);
        archived.EnsureSuccessStatusCode();
        var current = await archived.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        Assert.Null(current!.TripId);
        owner.DefaultRequestHeaders.Authorization = new("Bearer", current.Token);
        await AssertFreeRoutesAsync(owner, selected, HttpStatusCode.Unauthorized);

        // A subsequent sign-in can still reference the archived grant. Authorization must check the trip.
        var reopened = await LoginAsync(owner, "selected");
        owner.DefaultRequestHeaders.Authorization = new("Bearer", reopened.Token);
        await AssertFreeRoutesAsync(owner, selected, HttpStatusCode.Unauthorized);
        var saved = await db.TripPreparationItems.SingleAsync();
        Assert.Equal(selected, saved.TripId);
        Assert.Equal(1, saved.Revision);
        Assert.False(await db.JournalNotes.AnyAsync());
        Assert.False(await db.JournalFreeEntries.AnyAsync());
        Assert.False(await db.TripExpenses.AnyAsync());
    }

    private static async Task AssertFreeRoutesAsync(HttpClient client, Guid trip, HttpStatusCode preparation)
    {
        var path = $"/api/mobile/trips/{trip}";
        var date = new DateOnly(2026, 11, 1);
        await DeniedAsync("journal", new SaveJournalNoteRequest("note", 0, Guid.NewGuid()));
        await DeniedAsync("journal/free-entries", new SaveJournalFreeEntryRequest(
            "entry", "place", date, "notes", 0, Guid.NewGuid()));
        await DeniedAsync("expenses", new SaveExpenseRequest(
            1, "EUR", date, ExpenseCategory.Other, "test", null, null, 0, 0, Guid.NewGuid()));
        using var list = await client.GetAsync(path + "/preparation");
        Assert.Equal(preparation, list.StatusCode);
        using var put = await client.PutAsJsonAsync(path + "/preparation/reservations",
            new SaveTripPreparationItemRequest(preparation == HttpStatusCode.OK, preparation == HttpStatusCode.OK ? 0 : 1));
        Assert.Equal(preparation, put.StatusCode);

        async Task DeniedAsync<T>(string resource, T request)
        {
            using var get = await client.GetAsync($"{path}/{resource}");
            Assert.Equal(HttpStatusCode.Forbidden, get.StatusCode);
            using var save = await client.PutAsJsonAsync($"{path}/{resource}/{Guid.NewGuid()}", request, JsonOptions);
            Assert.Equal(HttpStatusCode.Forbidden, save.StatusCode);
        }
    }
}
