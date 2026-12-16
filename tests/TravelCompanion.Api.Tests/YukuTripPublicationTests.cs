using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class YukuTripEndpointTests
{
    private const string PublishPath = "/api/integrations/yuku/v1/trips/publish";
    private static readonly string SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static byte[] Envelope(byte[] json, Guid? tripId = null, int revision = 0, bool confirmHotel = true) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            trip = JsonNode.Parse(json), tripId, expectedRevision = revision,
            newPin = tripId is null ? "195672" : null, confirmPrimaryHotel = confirmHotel
        });

    // Build the message independently of the server, like the future client in Yuku.
    private static HttpRequestMessage SignedRequest(byte[] body, int offset = 0, string? key = null,
        string path = PublishPath, string purpose = "yuku.publish.v1")
    {
        var timestamp = DateTimeOffset.UtcNow.AddSeconds(offset).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var prefix = Encoding.ASCII.GetBytes(purpose + "\n" + timestamp + "\n");
        byte[] message = [.. prefix, .. body];
        var signature = HMACSHA256.HashData(Convert.FromBase64String(key ?? SigningKey), message);
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("X-Yuku-Timestamp", timestamp);
        request.Headers.Add("X-Yuku-Signature", "v1=" + Convert.ToBase64String(signature));
        return request;
    }

    private static async Task<YukuPublished> SendPublicationAsync(HttpClient client, byte[] body,
        HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = SignedRequest(body);
        using var response = await client.SendAsync(request);
        Assert.Equal(expected, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<YukuPublished>();
        Assert.NotNull(result);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return result;
    }

    private static async Task Reject(HttpClient client, HttpRequestMessage request, HttpStatusCode status, string code)
    {
        using var response = await client.SendAsync(request);
        Assert.Equal(status, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("195672", raw);
        Assert.DoesNotContain("PRIVATE", raw);
        Assert.DoesNotContain(SigningKey, raw);
        Assert.Equal(code, JsonNode.Parse(raw)!["code"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid")]
    [InlineData("YWJjZA==")]
    public async Task Missing_or_invalid_configuration_fails_closed(string? key)
    {
        await using var factory = new Factory(key);
        using var client = factory.CreateClient();
        await Reject(client, SignedRequest(Envelope(YukuTripSyncTests.Sample())),
            HttpStatusCode.ServiceUnavailable, "integration_disabled");
    }

    [Fact]
    public async Task Signature_binds_exact_bytes_and_timestamp_and_is_independent_of_mobile_sessions()
    {
        await using var factory = new Factory(SigningKey);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await YukuTripSyncTests.SeedAsync(db);
        var body = Envelope(YukuTripSyncTests.Sample());
        var wrongKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var tampered = SignedRequest(body);
        tampered.Content = new ByteArrayContent(Envelope(YukuTripSyncTests.Sample(time: "21:00")));
        tampered.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var missing = SignedRequest(body);
        missing.Headers.Remove("X-Yuku-Signature");
        missing.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-server-signature");
        var duplicate = SignedRequest(body);
        duplicate.Headers.Add("X-Yuku-Timestamp", "123");
        foreach (var request in new[] { tampered, missing, duplicate, SignedRequest(body, -360),
                     SignedRequest(body, 360), SignedRequest(body, key: wrongKey) })
            await Reject(client, request, HttpStatusCode.Unauthorized, "invalid_signature");
        Assert.Empty(db.Trips);
        Assert.Empty(db.YukuTripPublications);
    }

    [Fact]
    public async Task Invalid_payloads_do_not_publish_or_expose_private_fields()
    {
        await using var factory = new Factory(SigningKey);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await YukuTripSyncTests.SeedAsync(db);

        foreach (var invalid in new[] { "{", "null", """{"trip":{},"expectedRevision":0}""",
            """{"trip":{},"newPin":"195672","expectedRevision":0,"includeCodes":true}""",
            """{"trip":{},"newPin":"195672","expectedRevision":0,"expectedRevision":1}""" })
            await Reject(client, SignedRequest(Encoding.UTF8.GetBytes(invalid)), HttpStatusCode.BadRequest, "invalid_request");

        await Reject(client, SignedRequest(Envelope(YukuTripSyncTests.Sample(time: "29:00"))),
            HttpStatusCode.UnprocessableEntity, "invalid_trip");
        await Reject(client, SignedRequest(Envelope(YukuTripSyncTests.Sample(), confirmHotel: false)),
            HttpStatusCode.UnprocessableEntity, "confirm_primary_hotel");
        await Reject(client, SignedRequest(Envelope(YukuTripSyncTests.Sample(edit: t => t["updatedAt"] = "9999-12-01T00:00:00Z"))),
            HttpStatusCode.UnprocessableEntity, "invalid_version");
        var wrongType = SignedRequest(Envelope(YukuTripSyncTests.Sample()));
        wrongType.Content!.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await client.SendAsync(wrongType)).StatusCode);

        var large = new byte[YukuTripJson.MaxBytes + 1025];
        await Reject(client, SignedRequest(large), HttpStatusCode.RequestEntityTooLarge, "payload_too_large");
        var chunked = SignedRequest(large);
        chunked.Headers.TransferEncodingChunked = true;
        chunked.Content!.Headers.ContentLength = null;
        await Reject(client, chunked, HttpStatusCode.RequestEntityTooLarge, "payload_too_large");
        Assert.Empty(db.Trips);
        Assert.Empty(db.TripSynchronizationWorks);
    }

    [Fact]
    public async Task Signed_publication_protects_existing_links_and_credentials_and_retries_once()
    {
        await using var factory = new Factory(SigningKey);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await YukuTripSyncTests.SeedAsync(db);
        var original = Envelope(YukuTripSyncTests.Sample());
        var created = await SendPublicationAsync(client, original, HttpStatusCode.Created);
        Assert.True(created.Changed);
        Assert.Equal(1, created.Revision);
        Assert.Equal(created with { Changed = false }, await SendPublicationAsync(client, original));
        var hash = (await db.Trips.AsNoTracking().SingleAsync()).AccessPinHash;
        var service = scope.ServiceProvider.GetRequiredService<YukuTripSyncService>();
        var other = await service.PreviewAsync(YukuTripSyncTests.Sample(slug: "grupo-b"), false, default);
        var otherTrip = await service.PublishAsync(other, "245691", default);

        var next = YukuTripSyncTests.Sample(2, "21:00");
        var wrongPin = JsonNode.Parse(original)!;
        wrongPin["newPin"] = "987654";
        foreach (var invalid in new[]
        {
            Envelope(next), JsonSerializer.SerializeToUtf8Bytes(wrongPin),
            Envelope(next, otherTrip.TripId, 1), Envelope(next, created.TripId, 9),
            Envelope(YukuTripSyncTests.Sample(2, slug: "no-vinculado"), created.TripId, 1),
            Envelope(YukuTripSyncTests.Sample(1, "21:00"), created.TripId, 1),
            Envelope(YukuTripSyncTests.Sample(1), otherTrip.TripId, 1)
        })
            await Reject(client, SignedRequest(invalid), HttpStatusCode.Conflict, "publication_conflict");
        var update = Envelope(next, created.TripId, created.Revision);
        var published = await SendPublicationAsync(client, update);
        Assert.Equal(new YukuPublished(created.TripId, 2, true), published);
        Assert.Equal(published with { Changed = false }, await SendPublicationAsync(client, update));
        await Reject(client, SignedRequest(Envelope(YukuTripSyncTests.Sample(), created.TripId, 2)),
            HttpStatusCode.Conflict, "publication_conflict");
        await Reject(client, SignedRequest(Envelope(YukuTripSyncTests.Sample(3, "22:00"), created.TripId, 1)),
            HttpStatusCode.Conflict, "publication_conflict");
        var same = await SendPublicationAsync(client, Envelope(YukuTripSyncTests.Sample(3, "21:00"), created.TripId, 2));
        Assert.False(same.Changed);
        Assert.Equal(2, same.Revision);
        Assert.Equal(2, await db.Trips.CountAsync());
        Assert.Equal(2, await db.TripSynchronizationWorks.CountAsync(w => w.TripId == created.TripId));
        Assert.Equal(1, (await db.Trips.AsNoTracking().SingleAsync(t => t.Id == otherTrip.TripId)).PlanRevision);
        Assert.Equal(hash, (await db.Trips.AsNoTracking().SingleAsync(t => t.Id == created.TripId)).AccessPinHash);
        Assert.Equal(new TimeOnly(21, 0), (await db.Reservations.AsNoTracking()
            .SingleAsync(r => r.TripId == created.TripId && r.Title == "Cena")).StartsAt);
        Assert.All(await db.YukuTripPublications.ToListAsync(), p =>
        {
            Assert.DoesNotContain("CODE", p.SnapshotJson);
            Assert.DoesNotContain("PRIVATE", p.SnapshotJson);
            Assert.DoesNotContain("195672", p.SnapshotJson);
        });

        db.ChangeTracker.Clear();
        var trip = await db.Trips.SingleAsync(t => t.Id == created.TripId);
        trip.ExperienceMode = ExperienceMode.SelfServiceBuilder;
        await db.SaveChangesAsync();
        await Reject(client, SignedRequest(Envelope(YukuTripSyncTests.Sample(4), created.TripId, 2)),
            HttpStatusCode.Conflict, "publication_conflict");
    }

    [Fact]
    public async Task Admin_import_can_be_updated_by_server_but_private_codes_and_drafts_are_protected()
    {
        await using var factory = new Factory(SigningKey);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await YukuTripSyncTests.SeedAsync(db);
        var service = scope.ServiceProvider.GetRequiredService<YukuTripSyncService>();
        var admin = await service.PreviewAsync(YukuTripSyncTests.Sample(), false, default);
        var initial = await service.PublishAsync(admin, "195672", default);
        var body = Envelope(YukuTripSyncTests.Sample(2, "21:00"), initial.TripId, initial.Revision);
        var travelerLogin = await client.PostAsJsonAsync("/api/auth/pin-login", new PinLoginRequestDto("195672"));
        travelerLogin.EnsureSuccessStatusCode();
        var session = await travelerLogin.Content.ReadFromJsonAsync<AuthSessionDto>(Options);
        var unsigned = SignedRequest(body);
        unsigned.Headers.Remove("X-Yuku-Signature");
        unsigned.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session!.Token);
        await Reject(client, unsigned, HttpStatusCode.Unauthorized, "invalid_signature");
        var changed = await SendPublicationAsync(client, body);
        Assert.Equal(2, changed.Revision);
        var invalidUpdate = JsonNode.Parse(body)!;
        invalidUpdate["newPin"] = "654321";
        await Reject(client, SignedRequest(JsonSerializer.SerializeToUtf8Bytes(invalidUpdate)),
            HttpStatusCode.BadRequest, "invalid_request");
        var pendingPreview = await service.PreviewAsync(YukuTripSyncTests.Sample(3, "22:00"), true, default);
        var withCodes = await service.PublishAsync(pendingPreview, null, default);
        Assert.Equal(3, withCodes.Revision);
        await Reject(client, SignedRequest(Envelope(YukuTripSyncTests.Sample(4), initial.TripId, 3)),
            HttpStatusCode.Conflict, "publication_conflict");
        Assert.Equal("CODE", (await db.Reservations.AsNoTracking().SingleAsync(r => r.Title == "Cena")).ConfirmationCode);
        var withoutCodes = await service.PreviewAsync(YukuTripSyncTests.Sample(4), false, default);
        await service.PublishAsync(withoutCodes, null, default);
        db.TripPlanDrafts.Add(new() { TripId = initial.TripId, BasePlanRevision = 4 });
        await db.SaveChangesAsync();
        await Reject(client, SignedRequest(Envelope(YukuTripSyncTests.Sample(5, "21:00"), initial.TripId, 4)),
            HttpStatusCode.Conflict, "publication_conflict");
        Assert.Equal(4, await db.TripSynchronizationWorks.CountAsync());
    }

    [Fact]
    public async Task Publishing_has_its_own_rate_limit()
    {
        await using var factory = new Factory(SigningKey);
        using var client = factory.CreateClient();
        for (var i = 0; i < 30; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(PublishPath, new { })).StatusCode);
        var limited = await client.PostAsJsonAsync(PublishPath, new { });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Concurrent_signed_requests_commit_once_per_revision_in_postgres()
    {
        await using var pg = new PerformanceDatabase();
        await pg.InitializeAsync();
        await using var db = pg.Open();
        await YukuTripSyncTests.SeedAsync(db);
        await using var factory = new Factory(SigningKey, pg.ConnectionString);
        using var client = factory.CreateClient();
        var create = Envelope(YukuTripSyncTests.Sample());
        var responses = await Task.WhenAll(client.SendAsync(SignedRequest(create)), client.SendAsync(SignedRequest(create)));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        var first = await responses[0].Content.ReadFromJsonAsync<YukuPublished>();
        Assert.NotNull(first);
        var body = Envelope(YukuTripSyncTests.Sample(2, "21:00"), first.TripId, 1);
        var results = await Task.WhenAll(SendPublicationAsync(client, body), SendPublicationAsync(client, body));
        Assert.Single(results, r => r.Changed);
        Assert.Equal(2, await db.TripSynchronizationWorks.CountAsync());
        Assert.Equal(2, await db.YukuTripPublications.CountAsync());
        Assert.Equal(2, (await db.Trips.SingleAsync()).PlanRevision);
    }
}
