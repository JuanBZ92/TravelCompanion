using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task SetupRetry_rollback_of_a_failed_session_binding_leaves_no_orphan_and_can_be_retried()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var factory = new TrialApiFactory(database.ConnectionString);
        await factory.SeedAsync();
        using var owner = factory.CreateClient();
        var free = await LoginAsync(owner, "setup-rollback");
        owner.DefaultRequestHeaders.Authorization = new("Bearer", free.Token);
        var request = SetupWithTransfer();
        await using var db = database.Open();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION reject_test_binding() RETURNS trigger AS $$
                BEGIN RAISE EXCEPTION 'synthetic binding failure'; END;
            $$ LANGUAGE plpgsql;
            CREATE TRIGGER reject_test_binding BEFORE UPDATE OF "TripId" ON "AppUserSessions"
            FOR EACH ROW EXECUTE FUNCTION reject_test_binding();
            """);
        using var failed = await owner.PutAsJsonAsync(SetupPath, request);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.False(await db.Trips.AnyAsync());
        Assert.False(await db.BuilderSetupReceipts.AnyAsync());
        Assert.False(await db.BuilderAccessGrants.AnyAsync(g => g.TripId != null));
        Assert.Null((await db.AppUserSessions.AsNoTracking().SingleAsync()).TripId);
        await db.Database.ExecuteSqlRawAsync("""DROP TRIGGER reject_test_binding ON "AppUserSessions";""");
        var saved = await ConfigureBetaTripAsync(owner, request);
        Assert.Equal(saved.TripId, (await db.AppUserSessions.AsNoTracking().SingleAsync()).TripId);
        Assert.Equal(saved.TripId, (await db.Trips.SingleAsync()).Id);
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task SetupRetry_owns_the_receipt_and_synchronizes_timed_transfers_on_creation_edits_and_deletion()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var factory = new TrialApiFactory(database.ConnectionString);
        await factory.SeedAsync();
        using var owner = factory.CreateClient();
        var paid = await PostBetaAsync<AuthSessionDto>(owner, "/api/auth/pin-login",
            new PinLoginRequestDto("4321", Guid.NewGuid().ToString("N")));
        owner.DefaultRequestHeaders.Authorization = new("Bearer", paid.Token);
        var request = SetupWithTransfer();
        var attempts = await Task.WhenAll(ConfigureBetaTripAsync(owner, request), ConfigureBetaTripAsync(owner, request));
        var first = attempts[0];
        Assert.Equal(first.TripId, attempts[1].TripId);
        Assert.Equal(first.Revision, attempts[1].Revision);
        var transfer = Assert.Single(first.Schedule!.Items, x => x.Type != ReservationType.Lodging);
        Assert.Equal("Tokyo", transfer.City);
        Assert.Equal("Kyoto", transfer.TransferDestinationCity);
        Assert.Equal(new TimeOnly(10, 0), transfer.StartsAt);
        Assert.Equal(new TimeOnly(12, 0), transfer.EndsAt);
        Assert.Equal(first.Schedule.Items, attempts[1].Schedule!.Items);
        await using var db = database.Open();
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(first.TripId, (await db.AppUserSessions.AsNoTracking().SingleAsync()).TripId);
        Assert.Equal(first.TripId, (await db.BuilderSetupReceipts.AsNoTracking().SingleAsync()).TripId);
        Assert.Equal(1, await db.Trips.CountAsync());

        using var other = factory.CreateClient();
        var free = await LoginAsync(other, "setup-unrelated");
        other.DefaultRequestHeaders.Authorization = new("Bearer", free.Token);
        using var stolen = await other.PutAsJsonAsync(SetupPath, request);
        Assert.Equal(HttpStatusCode.Conflict, stolen.StatusCode);
        Assert.Null((await other.GetFromJsonAsync<BuilderTripSetupDto>(SetupPath, JsonOptions))!.TripId);
        using var changedPayload = await owner.PutAsJsonAsync(SetupPath, request with { TimeZoneId = "UTC" });
        Assert.Equal(HttpStatusCode.Conflict, changedPayload.StatusCode);

        var edit = SetupWithTransfer(dayOffset: 3) with { ExpectedRevision = first.Revision };
        var edited = await ConfigureBetaTripAsync(owner, edit);
        var repeated = await ConfigureBetaTripAsync(owner, edit);
        Assert.Equal(edited.TripId, repeated.TripId);
        var moved = Assert.Single(repeated.Schedule!.Items, x => x.Type != ReservationType.Lodging);
        Assert.Equal(transfer.Id, moved.Id);
        Assert.Equal(transfer.Date.AddDays(3), moved.Date);
        Assert.Equal(moved.Date, (await db.Reservations.AsNoTracking().SingleAsync(x => x.Type != ReservationType.Lodging)).Date);
        using var expired = await owner.PutAsJsonAsync(SetupPath, request);
        Assert.Equal(HttpStatusCode.Conflict, expired.StatusCode);

        var rerouted = SetupWithTransfer(dayOffset: 3, destination: "Osaka") with { ExpectedRevision = repeated.Revision };
        var next = await ConfigureBetaTripAsync(owner, rerouted);
        var updated = Assert.Single(next.Schedule!.Items, x => x.Type != ReservationType.Lodging);
        Assert.Equal("Osaka", updated.TransferDestinationCity);
        Assert.Equal("Osaka", (await db.Reservations.AsNoTracking().SingleAsync(x => x.Type != ReservationType.Lodging)).TransferDestinationCity);
        var removed = rerouted with
        {
            OperationId = Guid.NewGuid(), ExpectedRevision = next.Revision,
            Segments = [rerouted.Segments[0] with { TransferDeparture = null, TransferArrival = null }, rerouted.Segments[1]]
        };
        var noTimes = await ConfigureBetaTripAsync(owner, removed);
        Assert.Equal(next.Schedule.Items.Where(x => x.Type == ReservationType.Lodging), noTimes.Schedule!.Items);
        Assert.Equal("train", noTimes.Segments[0].TransportToNextCity);
        Assert.False(await db.Reservations.AnyAsync(x => x.Type != ReservationType.Lodging));

        using var delete = new HttpRequestMessage(HttpMethod.Delete, SetupPath)
        {
            Content = JsonContent.Create(new DeleteBuilderTripSetupRequest(first.TripId!.Value, noTimes.Revision))
        };
        using var deleted = await owner.SendAsync(delete);
        deleted.EnsureSuccessStatusCode();
        using var delayed = await owner.PutAsJsonAsync(SetupPath, request);
        Assert.Equal(HttpStatusCode.Conflict, delayed.StatusCode);
        Assert.False(await db.Trips.AnyAsync());
    }

    [Fact]
    public async Task SetupRetry_free_keeps_transport_metadata_without_adding_a_paid_event()
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var client = factory.CreateClient();
        var free = await LoginAsync(client, "setup-free");
        client.DefaultRequestHeaders.Authorization = new("Bearer", free.Token);
        var request = SetupWithTransfer();
        var leg = request.Segments[0];
        foreach (var invalid in new[]
        {
            leg with { TransportToNextCity = "unknown" }, leg with { TransferDeparture = null },
            leg with { TransferArrival = new TimeOnly(8, 0) }, leg with { TransferArrival = new TimeOnly(11, 0, 1) },
            leg with { EndsOn = leg.EndsOn.AddDays(-1) }
        })
        {
            using var rejected = await client.PutAsJsonAsync(SetupPath,
                request with { Segments = [invalid, request.Segments[1]] });
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        var created = await ConfigureBetaTripAsync(client, request);
        var replay = await ConfigureBetaTripAsync(client, request);
        Assert.Equal(created.TripId, replay.TripId);
        Assert.Equal(2, replay.Schedule!.Items.Count);
        Assert.All(replay.Schedule.Items, x => Assert.Equal(ReservationType.Lodging, x.Type));
        var read = await client.GetFromJsonAsync<BuilderTripSetupDto>(SetupPath, JsonOptions);
        Assert.Equal(request.Segments, read!.Segments);
        Assert.Equal(replay.Schedule.Items, read.Schedule!.Items);
    }

    [Fact]
    public async Task SetupRetry_respects_manual_removal_when_another_setup_edit_is_saved()
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var client = factory.CreateClient();
        var paid = await PostBetaAsync<AuthSessionDto>(client, "/api/auth/pin-login",
            new PinLoginRequestDto("4321", Guid.NewGuid().ToString("N")));
        client.DefaultRequestHeaders.Authorization = new("Bearer", paid.Token);
        var request = SetupWithTransfer();
        var created = await ConfigureBetaTripAsync(client, request);
        var id = Assert.Single(created.Schedule!.Items, x => x.Type != ReservationType.Lodging).Id;
        using var deleted = await client.DeleteAsync($"{ItemsPath}/{id}?expectedRevision={created.Revision}");
        deleted.EnsureSuccessStatusCode();
        var read = await client.GetFromJsonAsync<BuilderTripSetupDto>(SetupPath, JsonOptions);
        Assert.Null(read!.Segments[0].TransportToNextCity);
        var edit = request with { OperationId = Guid.NewGuid(), ExpectedRevision = read.Revision, Segments = read.Segments };
        Assert.Equal(created.Schedule.Items.Where(x => x.Type == ReservationType.Lodging),
            (await ConfigureBetaTripAsync(client, edit)).Schedule!.Items);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetupRetry_hotel_provider_failure_differs_from_empty_without_disclosing_hidden_places(bool isFree)
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        using var handler = new HotelLookupHandler();
        var google = new GooglePlacesService(handler,
            Microsoft.Extensions.Options.Options.Create(new GooglePlacesOptions { Enabled = true, ApiKey = "test" }),
            NullLogger<GooglePlacesService>.Instance);
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<IPlaceSource>(new SyntheticPlaces(
                new YukuCatalogItem("OpenHotel", "Synthetic Inn", "Tokyo", "hotel", 35.6m, 139.7m, Free: true),
                new YukuCatalogItem("LockedHotel", "Hidden Inn", "Tokyo", "hotel", 35.6m, 139.7m)));
            services.AddSingleton<IGooglePlacesService>(google);
        }));
        using var client = app.CreateClient();
        var session = isFree ? await LoginAsync(client, "setup-hotel") :
            await PostBetaAsync<AuthSessionDto>(client, "/api/auth/pin-login",
                new PinLoginRequestDto("4321", Guid.NewGuid().ToString("N")));
        client.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);
        Task<HttpResponseMessage> SearchAsync(string query) => client.PostAsJsonAsync("/api/mobile/places/autocomplete",
            new PlaceAutocompleteRequest(query, "Tokyo", Guid.NewGuid().ToString(), Mode: PlaceAutocompleteMode.Hotel));
        using var local = await SearchAsync("Synthetic");
        local.EnsureSuccessStatusCode();
        Assert.Contains("Synthetic Inn", await local.Content.ReadAsStringAsync());
        Assert.Equal(0, handler.Calls);
        using var unavailable = await SearchAsync(isFree ? "Hidden" : "Missing");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        var error = await unavailable.Content.ReadAsStringAsync();
        Assert.Contains("hotel_provider_unavailable", error);
        Assert.DoesNotContain("LockedHotel", error);
        Assert.DoesNotContain("Hidden Inn", error);
        using var empty = await SearchAsync("Missing");
        empty.EnsureSuccessStatusCode();
        Assert.Empty((await empty.Content.ReadFromJsonAsync<List<PlaceSuggestionDto>>())!);
        Assert.Equal(2, handler.Calls);
    }

    private static SaveBuilderTripSetupRequest SetupWithTransfer(int dayOffset = 0, string destination = "Kyoto")
    {
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10 + dayOffset);
        return new(day, day.AddDays(5), "Asia/Tokyo", 0,
            [new("Tokyo", day, day.AddDays(2), "Synthetic Hotel", TransportToNextCity: "train",
                TransferDeparture: new TimeOnly(10, 0), TransferArrival: new TimeOnly(12, 0)),
             new(destination, day.AddDays(2), day.AddDays(5), "Second Hotel")], Guid.NewGuid());
    }

    private sealed class HotelLookupHandler : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls { get; private set; }
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(++Calls == 1 ? new HttpResponseMessage(HttpStatusCode.BadGateway)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"suggestions":[]}""") });
    }
}
