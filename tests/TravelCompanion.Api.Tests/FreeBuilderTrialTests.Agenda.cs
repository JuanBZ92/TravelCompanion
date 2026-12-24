using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    private static readonly YukuCatalogItem Visit = new(
        "AgendaPlace", "Synthetic visit", "Tokyo", "place", 35.681m, 139.767m, Free: true);

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Agenda_free_validates_the_whole_interval_and_replays_one_creation_before_undo()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var factory = new TrialApiFactory(database.ConnectionString);
        await factory.SeedAsync();
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IPlaceSource>(new SyntheticPlaces(Visit, Visit with { GooglePlaceId = "Locked", Free = false }))));
        using var free = app.CreateClient();
        var user = await LoginAsync(free, "agenda-free");
        free.DefaultRequestHeaders.Authorization = new("Bearer", user.Token);
        var setup = await ConfigureBetaTripAsync(free, SetupWithTransfer());
        var trip = setup.TripId!.Value;
        var date = setup.ArrivalDate!.Value;
        await using var db = database.Open();
        Assert.False(db.Database.HasPendingModelChanges());
        var booking = new Reservation
        {
            Id = Guid.NewGuid(), TripId = trip, Title = "Synthetic booking", LocationName = "", City = "Tokyo",
            Date = date, StartsAt = new TimeOnly(9, 0), EndsAt = new TimeOnly(10, 30), TimeZoneId = "Asia/Tokyo",
            PlanningKind = ScheduleItemKind.ConfirmedReservation, Flexibility = ItineraryFlexibility.ConfirmedReservation,
            Owner = ItineraryItemOwner.Traveler, Address = "", Notes = "", ConfirmationCode = "Synthetic"
        };
        db.Reservations.Add(booking);
        await db.SaveChangesAsync();
        var request = VisitRequest(setup);
        foreach (var invalid in new[]
        {
            request with { DurationMinutes = 0 }, request with { DurationMinutes = 1441 },
            request with { EndsAt = new TimeOnly(11, 45) }, request with { Date = date.AddDays(-1) },
            request with { RecommendationId = PlaceSelection.IdFor("Locked") }
        })
        {
            using var rejected = await free.PostAsJsonAsync(ItemsPath, invalid, JsonOptions);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        using var lockedDay = await free.PostAsJsonAsync(ItemsPath, request with { Date = date.AddDays(3) }, JsonOptions);
        Assert.Equal(HttpStatusCode.PaymentRequired, lockedDay.StatusCode);
        using var late = await free.PostAsJsonAsync(ItemsPath, request with
        {
            Date = date.AddDays(2), StartsAt = new TimeOnly(23, 30), EndsAt = new TimeOnly(0, 30)
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, late.StatusCode);
        foreach (var start in new[] { new TimeOnly(8, 30), new TimeOnly(10, 0) })
        {
            using var blocked = await free.PostAsJsonAsync(ItemsPath, request with
            {
                StartsAt = start, EndsAt = start.AddMinutes(60)
            }, JsonOptions);
            Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
            Assert.True((await blocked.Content.ReadFromJsonAsync<ItineraryItemMutationResponse>(JsonOptions))!.HasOverlap);
        }
        Assert.Equal(1, await db.Reservations.CountAsync(x => x.Type != ReservationType.Lodging));

        var replies = await Task.WhenAll(PostBetaAsync<ItineraryItemMutationResponse>(free, ItemsPath, request),
            PostBetaAsync<ItineraryItemMutationResponse>(free, ItemsPath, request));
        var created = replies[0];
        var item = created.Item!.Id;
        Assert.Equal(item, replies[1].Item!.Id);
        Assert.Equal(created.Revision, replies[1].CreationRevision);
        Assert.Equal(setup.Revision + 1, created.CreationRevision);
        Assert.Equal(created.Item.PeriodKey, replies[1].Item!.PeriodKey);
        var replay = await PostBetaAsync<ItineraryItemMutationResponse>(free, ItemsPath, request with
        {
            ExpectedRevision = created.Revision
        });
        Assert.Equal(item, replay.Item!.Id);
        using var changed = await free.PostAsJsonAsync(ItemsPath, request with { Date = date.AddDays(1) }, JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        var agenda = (await free.GetFromJsonAsync<BuilderTripSetupDto>(SetupPath, JsonOptions))!.Schedule!;
        Assert.Single(agenda.Items, i => i.Id == item);
        Assert.Equal(2, agenda.Items.Count(x => x.Type != ReservationType.Lodging));
        var remove = UndoPath(item, trip, created.Revision);
        using var wrongTrip = await free.DeleteAsync(UndoPath(item, Guid.NewGuid(), created.Revision));
        Assert.Equal(HttpStatusCode.Forbidden, wrongTrip.StatusCode);
        using var protectedItem = await free.DeleteAsync(UndoPath(booking.Id, trip, created.Revision));
        Assert.Equal(HttpStatusCode.Forbidden, protectedItem.StatusCode);
        using var direct = await free.DeleteAsync($"{ItemsPath}/{booking.Id}?expectedRevision={created.Revision}");
        Assert.Equal(HttpStatusCode.Forbidden, direct.StatusCode);
        using (var lost = await free.DeleteAsync(remove)) lost.EnsureSuccessStatusCode();
        var refreshed = (await free.GetFromJsonAsync<BuilderTripSetupDto>(SetupPath, JsonOptions))!.Schedule!;
        Assert.Equal(trip, refreshed.TripId);
        Assert.Equal(booking.Id, Assert.Single(refreshed.Items, x => x.Type != ReservationType.Lodging).Id);
        Assert.Equal(setup.Schedule!.Items, refreshed.Items.Where(x => x.Type == ReservationType.Lodging));
        Assert.Equal(created.Revision + 1, refreshed.Revision);
        using var repeated = await free.DeleteAsync(remove);
        Assert.Equal(HttpStatusCode.NotFound, repeated.StatusCode);
        using var delayed = await free.PostAsJsonAsync(ItemsPath, request, JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, delayed.StatusCode);
        Assert.Equal(booking.Id, (await db.Reservations.SingleAsync(x => x.Type != ReservationType.Lodging)).Id);
        Assert.Equal(refreshed.Revision, (await db.Trips.SingleAsync()).PlanRevision);
    }

    [Fact]
    public async Task Agenda_undo_removes_just_the_selected_visit_to_the_same_place()
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IPlaceSource>(new SyntheticPlaces(Visit))));
        using var free = app.CreateClient();
        var session = await LoginAsync(free, "repeat-visit");
        free.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);
        var setup = await ConfigureBetaTripAsync(free, FutureSetup());
        var request = VisitRequest(setup);
        var first = await PostBetaAsync<ItineraryItemMutationResponse>(free, ItemsPath, request);
        var second = await PostBetaAsync<ItineraryItemMutationResponse>(free, ItemsPath, request with
        {
            StartsAt = new TimeOnly(15, 0), EndsAt = new TimeOnly(16, 0), PeriodKey = "afternoon",
            ExpectedRevision = first.Revision, IdempotencyKey = Guid.NewGuid().ToString("N")
        });
        Assert.NotEqual(first.Item!.Id, second.Item!.Id);
        using var remove = await free.DeleteAsync(UndoPath(second.Item.Id, setup.TripId!.Value, second.Revision));
        remove.EnsureSuccessStatusCode();
        var removed = await remove.Content.ReadFromJsonAsync<ItineraryItemMutationResponse>(JsonOptions);
        Assert.Equal(second.Item.Id, removed!.DeletedItemId);
        var current = await free.GetFromJsonAsync<BuilderTripSetupDto>(SetupPath, JsonOptions);
        Assert.Equal(first.Item.Id, Assert.Single(current!.Schedule!.Items, x => x.Type != ReservationType.Lodging).Id);
    }

    [Fact]
    public async Task Agenda_cancellation_before_the_catalog_responds_persists_nothing()
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        var delayed = new DelayedAgendaSource();
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IPlaceSource>(delayed)));
        using var client = app.CreateClient();
        var user = await LoginAsync(client, "cancel-visit");
        client.DefaultRequestHeaders.Authorization = new("Bearer", user.Token);
        var setup = await ConfigureBetaTripAsync(client, FutureSetup());
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var pending = client.PostAsJsonAsync(ItemsPath, VisitRequest(setup), JsonOptions, cancel.Token);
        await delayed.Entered.Task.WaitAsync(cancel.Token);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        var read = await client.GetFromJsonAsync<BuilderTripSetupDto>(SetupPath, JsonOptions);
        Assert.Equal(setup.Revision, read!.Revision);
        Assert.Equal(setup.Schedule!.Items, read.Schedule!.Items);
    }

    [Fact]
    public async Task Agenda_undo_cannot_delete_another_edit_even_with_a_refreshed_revision()
    {
        await using var factory = new TrialApiFactory();
        await factory.SeedAsync();
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IPlaceSource>(new SyntheticPlaces(Visit))));
        using var first = app.CreateClient();
        using var second = app.CreateClient();
        async Task LoginPaidAsync(HttpClient client)
        {
            var session = await PostBetaAsync<AuthSessionDto>(client, "/api/auth/pin-login",
                new PinLoginRequestDto("4321", Guid.NewGuid().ToString("N")));
            client.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);
        }
        await LoginPaidAsync(first);
        var setup = await ConfigureBetaTripAsync(first, FutureSetup());
        var request = VisitRequest(setup);
        var added = await PostBetaAsync<ItineraryItemMutationResponse>(first, ItemsPath, request);
        await LoginPaidAsync(second);
        var item = added.Item!.Id;
        using var edited = await second.PatchAsJsonAsync($"{ItemsPath}/{item}", request with
        {
            ExpectedRevision = added.Revision, Notes = "Second device", StartsAt = new TimeOnly(13, 30),
            EndsAt = new TimeOnly(14, 30), PeriodKey = "midday"
        }, JsonOptions);
        edited.EnsureSuccessStatusCode();
        var replay = await PostBetaAsync<ItineraryItemMutationResponse>(first, ItemsPath, request);
        Assert.Equal(added.CreationRevision, replay.CreationRevision);
        Assert.Equal(added.Revision + 1, replay.Revision);
        foreach (var revision in new[] { added.Revision, replay.Revision })
        {
            using var refused = await first.DeleteAsync(UndoPath(item, setup.TripId!.Value, revision));
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        }
        var read = Assert.Single((await ReadBetaScheduleAsync(second)).Items, x => x.Type != ReservationType.Lodging);
        Assert.Equal("Second device", read.Notes);
        Assert.Equal(new TimeOnly(13, 30), read.StartsAt);
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Agenda_delayed_request_cannot_write_after_logout_or_adopt_a_different_trip()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var factory = new TrialApiFactory(database.ConnectionString);
        await factory.SeedAsync();
        var delayed = new DelayedAgendaSource();
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IPlaceSource>(delayed)));
        using var first = app.CreateClient();
        using var other = app.CreateClient();
        var owner = await LoginAsync(first, "agenda-owner");
        first.DefaultRequestHeaders.Authorization = new("Bearer", owner.Token);
        var traveler = await LoginAsync(other, "agenda-other");
        other.DefaultRequestHeaders.Authorization = new("Bearer", traveler.Token);
        var setup = await ConfigureBetaTripAsync(first, FutureSetup());
        var second = await ConfigureBetaTripAsync(other, FutureSetup());
        Assert.NotEqual(setup.TripId, second.TripId);
        var request = VisitRequest(setup);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var pending = first.PostAsJsonAsync(ItemsPath, request, JsonOptions, timeout.Token);
        await delayed.Entered.Task.WaitAsync(timeout.Token);
        try
        {
            using var logout = await first.PostAsync("/api/auth/logout", null, timeout.Token);
            logout.EnsureSuccessStatusCode();
            using var unrelated = await other.PostAsJsonAsync(ItemsPath, request, JsonOptions, timeout.Token);
            Assert.Equal(HttpStatusCode.Forbidden, unrelated.StatusCode);
        }
        finally { delayed.Release.TrySetResult(); }
        using var outcome = await pending;
        Assert.Equal(HttpStatusCode.Forbidden, outcome.StatusCode);
        await using var db = database.Open();
        Assert.False(await db.Reservations.AnyAsync(x => x.Type != ReservationType.Lodging));
        Assert.All(await db.Trips.ToListAsync(), t => Assert.Equal(1, t.PlanRevision));
    }

    private sealed class DelayedAgendaSource : IPlaceSource
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<PlaceSelection> ReadAsync(CancellationToken ct)
        {
            Entered.TrySetResult();
            await Release.Task.WaitAsync(ct);
            return new PlaceSelection([Visit], new HashSet<string>());
        }
    }

    private static ItineraryItemMutationRequest VisitRequest(BuilderTripSetupDto setup) =>
        new(PlaceSelection.IdFor(Visit.GooglePlaceId), null, Visit.Name, setup.ArrivalDate!.Value, "morning",
            true, new TimeOnly(10, 30), new TimeOnly(11, 30), "Tokyo", null, null, null, null, null,
            setup.Revision, Guid.NewGuid().ToString("N"), DurationMinutes: 60, TimeZoneId: "Asia/Tokyo")
        { ExpectedTripId = setup.TripId };

    private static string UndoPath(Guid item, Guid trip, int revision) =>
        $"{ItemsPath}/{item}?expectedRevision={revision}&undo=true&expectedTripId={trip}";
}
