using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class YukuTripEndpointTests
{
    private const string Path = "/admin/import/yuku-trip";
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed class Factory(string? signingKey = null, string? postgres = null, string? catalogKey = null) : WebApplicationFactory<Program>
    {
        public readonly Listener Listener = new();
        private readonly string database = $"yuku-{Guid.NewGuid():N}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<TravelCompanionDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<TravelCompanionDbContext>>();
                services.AddDbContext<TravelCompanionDbContext>(o =>
                {
                    if (postgres is null) o.UseInMemoryDatabase(database);
                    else o.UseNpgsql(postgres, p => p.EnableRetryOnFailure());
                });
                services.PostConfigure<YukuPublishingOptions>(o => o.SigningKey = signingKey ?? "");
                services.PostConfigure<YukuPublishingOptions>(o => o.CatalogSigningKey = catalogKey ?? "");
                services.PostConfigure<TelemetryConfiguration>(o => o.DisableTelemetry = true);
                services.PostConfigure<AdminAuthOptions>(o => { o.Username = "test"; o.Password = "test-only"; });
                services.RemoveAll<IHostedService>();
                services.AddSingleton<ITripPublicationListener>(Listener);
            });
        }
    }

    private sealed class Listener : ITripPublicationListener
    {
        public readonly List<(Guid Trip, Guid User, int Revision)> Events = [];
        public Task PublishedAsync(Guid tripId, Guid appUserId, int revision, CancellationToken ct)
        {
            Events.Add((tripId, appUserId, revision));
            return Task.CompletedTask;
        }
    }

    private static string Token(string html) => Regex.Match(html,
        """name="__RequestVerificationToken"[^>]+value="([^"]+)""").Groups[1].Value;

    [Fact]
    public async Task Admin_requires_authentication_antiforgery_and_a_single_use_preview()
    {
        await using var factory = new Factory(SigningKey);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await YukuTripSyncTests.SeedAsync(db);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(Path)).StatusCode);

        var login = await client.GetStringAsync("/login");
        var auth = await client.PostAsync("/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Username"] = "test", ["Input.Password"] = "test-only", ["__RequestVerificationToken"] = Token(login)
        }));
        Assert.Equal(HttpStatusCode.Redirect, auth.StatusCode);
        var page = await client.GetStringAsync(Path);
        var noSignature = await client.PostAsJsonAsync(PublishPath, new { });
        Assert.Equal(HttpStatusCode.Unauthorized, noSignature.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(Path + "?handler=Preview", null)).StatusCode);
        var form = new MultipartFormDataContent
        {
            { new StringContent(Token(page)), "__RequestVerificationToken" },
            { new ByteArrayContent(YukuTripSyncTests.Sample()), "file", "plan.json" }
        };
        var preview = await client.PostAsync(Path + "?handler=Preview", form);
        preview.EnsureSuccessStatusCode();
        var html = await preview.Content.ReadAsStringAsync();
        Assert.Contains("Crear viaje Premium", html);
        Assert.Contains("20:00", html);
        Assert.DoesNotContain("PRIVATE", html);
        Assert.DoesNotContain("CODE", html);
        Assert.Empty(db.Trips);
        var ticket = Regex.Match(html, """name="ticket" value="([^"]+)""").Groups[1].Value;
        Assert.True(Guid.TryParse(ticket, out _));

        Task<HttpResponseMessage> Confirm(string value) => client.PostAsync(Path + "?handler=Publish",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["ticket"] = value, ["newPin"] = "195672", ["__RequestVerificationToken"] = Token(html)
            }));
        Assert.Equal(HttpStatusCode.OK, (await Confirm(Guid.NewGuid().ToString())).StatusCode);
        Assert.Empty(db.Trips);
        Assert.Equal(HttpStatusCode.Redirect, (await Confirm(ticket)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Confirm(ticket)).StatusCode);
        Assert.Single(db.Trips);
        Assert.Single(db.YukuTripPublications);
        var repeat = new MultipartFormDataContent
        {
            { new StringContent(Token(page)), "__RequestVerificationToken" },
            { new ByteArrayContent(YukuTripSyncTests.Sample()), "file", "plan.json" }
        };
        var link = await client.PostAsync(Path + "?handler=Preview", repeat);
        link.EnsureSuccessStatusCode();
        Assert.Contains((await db.Trips.SingleAsync()).Id.ToString(), await link.Content.ReadAsStringAsync());
        Assert.Empty(factory.Listener.Events);
        var worker = new TripSynchronizationWorker(factory.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<TripSynchronizationWorker>.Instance);
        Assert.Equal(1, await worker.ProcessBatchAsync(default));
        Assert.Equal(0, await worker.ProcessBatchAsync(default));
        var trip = await db.Trips.SingleAsync();
        Assert.Equal((trip.Id, trip.AppUserId!.Value, 1), Assert.Single(factory.Listener.Events));
    }

    [Fact]
    public async Task Premium_session_reads_its_own_updated_schedule_but_cannot_edit_it()
    {
        await VerifyScheduleAsync(YukuTripSyncTests.Sample(), 2, 3, 1, 1, 0);
    }

    private sealed class NovemberFactAttribute : FactAttribute
    {
        public NovemberFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("YUKU_NOVEMBER_JSON")))
                Skip = "Optional: set YUKU_NOVEMBER_JSON to a private local November export.";
        }
    }

    [NovemberFact]
    public async Task Local_November_export_preserves_all_visits_and_updates_one_dinner_in_memory()
    {
        var file = Environment.GetEnvironmentVariable("YUKU_NOVEMBER_JSON")!;
        await VerifyScheduleAsync(await File.ReadAllBytesAsync(file), 10, 89, 17, 3, 4, signed: true);
    }

    private static async Task VerifyScheduleAsync(byte[] json, int days, int visits, int bookings, int stays, int multiple,
        bool signed = false)
    {
        await using var factory = new Factory(SigningKey);
        using var server = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await YukuTripSyncTests.SeedAsync(db);
        var service = scope.ServiceProvider.GetRequiredService<YukuTripSyncService>();
        var preview = await service.PreviewAsync(json, false, default);
        Assert.Equal(days, preview.Export.Plan.Days.Length);
        Assert.Equal(visits, preview.Export.Plan.Days.Sum(d => d.Visits.Length));
        var created = signed
            ? await SendPublicationAsync(server, Envelope(json), HttpStatusCode.Created)
            : await service.PublishAsync(preview, "195672", default);
        Assert.Equal(days * 4, await db.TripDayBlocks.CountAsync());
        var other = await service.PreviewAsync(YukuTripSyncTests.Sample(slug: "other-trip"), false, default);
        await service.PublishAsync(other, "245691", default);

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var login = await client.PostAsJsonAsync("/api/auth/pin-login", new PinLoginRequestDto("195672"));
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<AuthSessionDto>(Options);
        Assert.NotNull(session);
        Assert.Equal(created.TripId, session.TripId);
        Assert.Equal(ExperienceMode.CuratedPremium, session.ExperienceMode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        var schedule = await client.GetFromJsonAsync<TripScheduleDto>("/api/me/schedule", Options);
        Assert.NotNull(schedule);
        Assert.Equal(created.TripId, schedule.TripId);
        Assert.Equal(visits + stays, schedule.Items.Count);
        Assert.Equal(stays, schedule.Items.Count(i => i.Type == ReservationType.Lodging));
        if (preview.Export.Plan.Days[^1].Departure)
            Assert.True(schedule.Items.Where(i => i.Type == ReservationType.Lodging).All(i => i.EndsOn <= schedule.EndsOn));
        Assert.Equal(bookings, schedule.Items.Count(i => i.Type == ReservationType.Event && i.IsConfirmedReservation));
        Assert.Equal(multiple, schedule.Items.Count(i => i.Notes.Contains("Turnos:") && i.ReminderEnabled == false));
        Assert.True(schedule.Items.All(i => i.ConfirmationCode.Length == 0));
        Assert.Equal(1, schedule.Revision);

        var node = JsonNode.Parse(json)!;
        var selection = node["days"]!.AsArray().SelectMany(d => d!["moments"]!.AsArray())
            .SelectMany(m => new[] { m!["places"], m["food"] })
            .SelectMany(slot => slot!["selections"]!.AsArray()).First(s => s!["reservation"]?["time"]?.ToString() == "20:00");
        selection!["reservation"]!["time"] = "21:00";
        node["updatedAt"] = preview.Export.UpdatedAtUtc.AddMinutes(1);
        var modified = JsonSerializer.SerializeToUtf8Bytes(node);
        var changed = await service.PreviewAsync(modified, false, default);
        Assert.Equal((0, 0), (changed.Added, changed.Removed));
        Assert.True(changed.Changes.Count == 1 && changed.Changes[0].Contains("20:00") && changed.Changes[0].Contains("21:00"));
        if (signed)
        {
            var body = Envelope(modified, created.TripId, created.Revision);
            Assert.True((await SendPublicationAsync(server, body)).Changed);
            Assert.False((await SendPublicationAsync(server, body)).Changed);
        }
        else
        {
            await service.PublishAsync(changed, null, default);
            Assert.False((await service.PublishAsync(changed, null, default)).Changed);
        }
        var updated = await client.GetFromJsonAsync<TripScheduleDto>("/api/me/schedule", Options);
        Assert.NotNull(updated);
        var before = schedule.Items.ToDictionary(i => i.Id);
        Assert.Equal(before.Count, updated.Items.Count);
        var changedTimes = updated.Items.Where(i => before[i.Id].StartsAt != i.StartsAt).ToArray();
        Assert.True(changedTimes.Length == 1, "Only the edited reservation should change time.");
        Assert.Equal(new TimeOnly(21, 0), changedTimes[0].StartsAt);
        Assert.Equal(2, updated.Revision);
        var today = await client.GetFromJsonAsync<TodayDto>(
            $"/api/mobile/today?date={changedTimes[0].Date:yyyy-MM-dd}", Options);
        Assert.NotNull(today);
        Assert.NotNull(today.HotelBase);
        Assert.Contains(today.Sections.SelectMany(s => s.Reservations).Select(r => (r.Id, r.StartsAt)),
            pair => pair.Id == changedTimes[0].Id && pair.StartsAt == new TimeOnly(21, 0));
        var state = await client.GetFromJsonAsync<MobileSyncStateDto>("/api/mobile/sync-state", Options);
        Assert.NotNull(state);
        Assert.Equal(2, state.ItineraryVersion);
        Assert.False(state.Capabilities.CanEditItinerary);
        var deletion = await client.DeleteAsync($"/api/mobile/itinerary/{changedTimes[0].Id}?expectedRevision=2");
        Assert.Equal(HttpStatusCode.Forbidden, deletion.StatusCode);
        Assert.Equal(1, await db.Trips.Where(t => t.Id != created.TripId).Select(t => t.PlanRevision).SingleAsync());
    }
}
