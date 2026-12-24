using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    [Fact]
    public Task Beta_manual_write_and_selection_only_replay_the_same_payload() => CheckBetaReplayAsync(null);

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_beta_restarts_after_lost_manual_and_selection_ack_without_duplicate_usage()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await CheckBetaReplayAsync(database.ConnectionString);
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_beta_manual_double_submit_commits_one_reservation_and_one_revision()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var host = new InternalTestingFactory(database.ConnectionString, betaCatalog: true);
        var barrier = new ConcurrentManualCreationBarrier();
        await using var factory = host.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Configure<MvcOptions>(options => options.Filters.Add(barrier))));
        using var scope = factory.Services.CreateScope();
        var config = BetaConfiguration();
        await SeedBetaAsync(scope.ServiceProvider, config);
        using var client = factory.CreateClient();
        await SignInBetaAsync(client, config, "V7");
        var trip = BetaTrip(7);
        var setup = await ConfigureBetaTripAsync(client, trip);
        var dinner = BetaEvents(trip, 7).Single() with { ExpectedRevision = setup.Revision };
        var results = await Task.WhenAll(SaveBetaPlanAsync(client, dinner), SaveBetaPlanAsync(client, dinner));
        Assert.Equal(results[0].Id, results[1].Id);
        var schedule = await ReadBetaScheduleAsync(client);
        Assert.Equal(setup.Revision + 1, schedule.Revision);
        Assert.Equal(results[0].Id, Assert.Single(schedule.Items, x => x.Type != ReservationType.Lodging).Id);
        await using var verify = database.Open();
        var row = await verify.Reservations.SingleAsync(x => x.Type != ReservationType.Lodging);
        Assert.Equal(results[0].Id, row.Id);
        Assert.Equal(setup.TripId, row.TripId);
        Assert.Equal(dinner.Title, row.Title);
        Assert.Equal(0, await verify.AssistantDailyUsages.SumAsync(usage => usage.SuccessfulRequests));
    }

    // Both HTTP requests reach the action before either can write. Never wait inside the trip lock.
    private sealed class ConcurrentManualCreationBarrier : IAsyncActionFilter
    {
        private readonly TaskCompletionSource both = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int arrivals;

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var request = context.HttpContext.Request;
            if (request.Path == ItemsPath && request.Method == "POST")
            {
                if (Interlocked.Increment(ref arrivals) == 2) both.TrySetResult();
                await both.Task.WaitAsync(TimeSpan.FromSeconds(15), context.HttpContext.RequestAborted);
            }
            await next();
        }
    }

    private static async Task CheckBetaReplayAsync(string? connection)
    {
        await using var factory = new InternalTestingFactory(connection, betaCatalog: true);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var config = BetaConfiguration();
        await SeedBetaAsync(scope.ServiceProvider, config);
        var request = BetaTrip(7);
        var dinner = BetaEvents(request, 7).Single() with { ExpectedRevision = 1 };
        using (var first = factory.CreateClient())
        {
            await SignInBetaAsync(first, config, "V7");
            await ConfigureBetaTripAsync(first, request);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                first.PostAsJsonAsync(ItemsPath, dinner, JsonOptions, cancelled.Token));
            Assert.Equal(ReservationType.Lodging, Assert.Single((await ReadBetaScheduleAsync(first)).Items).Type);
            using var lost = await first.PostAsJsonAsync(ItemsPath, dinner, JsonOptions);
            lost.EnsureSuccessStatusCode();
        }
        var saved = await db.Reservations.AsNoTracking().SingleAsync(x => x.Type != ReservationType.Lodging);
        var trip = saved.TripId;
        using var second = factory.CreateClient();
        await SignInBetaAsync(second, config, "V7");
        var replay = await SaveBetaPlanAsync(second, dinner);
        Assert.Equal(saved.Id, replay.Id);
        var retry = await PostBetaAsync<ItineraryItemMutationResponse>(second, ItemsPath,
            dinner with { ConfirmOverlap = true, ExpectedRevision = 2 });
        Assert.Equal(saved.Id, retry.Item!.Id);
        Assert.Equal(2, retry.Revision);
        using (var mismatch = await second.PostAsJsonAsync(ItemsPath, dinner with { Title = "Otra cena" }, JsonOptions))
            Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);

        var generation = new DayPlanRequest(trip, 2, request.ArrivalDate, 7, Guid.NewGuid());
        var plan = await GenerateBetaWeekAsync(second, generation);
        var target = plan.Days[0].Stops[0];
        var selection = new DayPlanApplyRequest(plan.OperationId, trip, 2, Guid.NewGuid(), [target.Id]);
        using (var lost = await second.PostAsJsonAsync(PlansPath + "/apply", selection, JsonOptions))
            lost.EnsureSuccessStatusCode();
        var applied = await db.Reservations.AsNoTracking().SingleAsync(r => r.ClientMutationId == target.Id);
        using var third = factory.CreateClient();
        await SignInBetaAsync(third, config, "V7");
        var confirmed = await PostBetaAsync<DayPlanApplyResponse>(third, PlansPath + "/apply", selection);
        Assert.Equal(3, confirmed.Revision);
        Assert.Equal(applied.Id, Assert.Single(confirmed.Items).Id);
        using var changed = await third.PostAsJsonAsync(PlansPath + "/apply",
            selection with { SelectedStopIds = [plan.Days[1].Stops[0].Id] }, JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        Assert.Equal(3, (await ReadBetaScheduleAsync(third)).Revision);
        Assert.Equal(2, await db.Reservations.CountAsync(x => x.Type != ReservationType.Lodging));
        Assert.Equal(1, await db.PlanningApplicationReceipts.CountAsync());
        Assert.Equal(1, (await db.AssistantDailyUsages.AsNoTracking().SingleAsync()).SuccessfulRequests);
    }

    [Fact]
    public Task Beta_v14_train_edit_interrupts_generation_and_blocks_stale_apply() => CheckTrainRaceAsync(null);

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_beta_v14_train_edit_interrupts_generation_and_blocks_stale_apply()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await CheckTrainRaceAsync(database.ConnectionString);
    }

    private static async Task CheckTrainRaceAsync(string? connection)
    {
        await using var host = new InternalTestingFactory(connection, betaCatalog: true);
        var source = new BetaCatalogDuringEdit();
        await using var factory = host.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IPlaceSource>(source)));
        using var scope = factory.Services.CreateScope();
        var config = BetaConfiguration();
        await SeedBetaAsync(scope.ServiceProvider, config);
        using var planner = factory.CreateClient();
        using var editor = factory.CreateClient();
        await SignInBetaAsync(planner, config, "V14");
        var trip = BetaTrip(14);
        var saved = await ConfigureBetaTripAsync(planner, trip);
        var train = BetaEvents(trip, 14)[0] with { ExpectedRevision = saved.Revision };
        var item = await SaveBetaPlanAsync(planner, train);
        var second = await SignInBetaAsync(editor, config, "V14");
        Assert.Equal(saved.TripId, second.TripId);
        var request = new DayPlanRequest(saved.TripId!.Value, 2, trip.ArrivalDate, 7, Guid.NewGuid());
        var previous = await GenerateBetaWeekAsync(planner, request);
        var apply = new DayPlanApplyRequest(previous.OperationId, request.TripId, 2, Guid.NewGuid(),
            [previous.Days[4].Stops.First().Id]);
        var moved = train with
        {
            StartsAt = new(14, 0), EndsAt = new(16, 15), PeriodKey = "midday",
            ExpectedRevision = 2, IdempotencyKey = Guid.NewGuid().ToString("N")
        };
        source.OnNextRead = () => SaveBetaPlanAsync(editor, moved, item.Id);
        using var race = await planner.PostAsJsonAsync(PlansPath, request with { OperationId = Guid.NewGuid() }, JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, race.StatusCode);
        Assert.Equal("stale", (await race.Content.ReadFromJsonAsync<DayPlanErrorDto>(JsonOptions))!.Code);
        using var conflict = await planner.PostAsJsonAsync(PlansPath + "/apply", apply, JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        var fresh = await ReadBetaScheduleAsync(planner);
        Assert.Equal(3, fresh.Revision);
        Assert.Equal(moved.StartsAt, Assert.Single(fresh.Items, x => x.Type != ReservationType.Lodging).StartsAt);
        var updated = await GenerateBetaWeekAsync(planner, request with
        {
            OperationId = Guid.NewGuid(), ExpectedRevision = fresh.Revision
        });
        Assert.Contains(updated.Days[4].Stops, s => s.PeriodKey == "morning" && s.Place!.StartsWith("Tokyo,"));
        Assert.Contains(updated.Days[4].Stops, s => s.PeriodKey == "night" && s.Place!.StartsWith("Kyoto,"));
        Assert.Contains("afternoon", updated.Days[4].MissingMoments);
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        Assert.Equal(2, (await db.AssistantDailyUsages.AsNoTracking().SingleAsync()).SuccessfulRequests);
        Assert.Empty(await db.PlanningApplicationReceipts.ToListAsync());
    }

    private sealed class BetaCatalogDuringEdit : IPlaceSource
    {
        public Func<Task>? OnNextRead { get; set; }

        public async Task<PlaceSelection> ReadAsync(CancellationToken cancellationToken)
        {
            if (OnNextRead is { } edit)
            {
                OnNextRead = null;
                await edit();
            }
            return InternalBetaCatalog.Create();
        }
    }

    [Theory]
    [InlineData("expired session")]
    [InlineData("expired pass")]
    [InlineData("revoked pass")]
    [InlineData("read only")]
    public async Task Beta_account_switch_and_access_loss_block_writes_and_proposal_confirmation(string mode)
    {
        await using var factory = new InternalTestingFactory(null, betaCatalog: true);
        using var scope = factory.Services.CreateScope();
        var config = BetaConfiguration();
        await SeedBetaAsync(scope.ServiceProvider, config);
        using var first = factory.CreateClient();
        var owner = await SignInBetaAsync(first, config, "V7");
        var request = BetaTrip(7);
        var setup = await ConfigureBetaTripAsync(first, request);
        var trip = setup.TripId!.Value;
        var plan = await GenerateBetaWeekAsync(first, new(trip, 1, request.ArrivalDate, 7, Guid.NewGuid()));
        var apply = new DayPlanApplyRequest(plan.OperationId, trip, 1, Guid.NewGuid(), [plan.Days[0].Stops[0].Id]);

        using var control = factory.CreateClient();
        var other = await SignInBetaAsync(control, config, "Control");
        Assert.NotEqual(owner.UserId, other.UserId);
        var otherTrip = await ConfigureBetaTripAsync(control, BetaTrip(14));
        Assert.NotEqual(trip, otherTrip.TripId);
        using var foreign = await control.PostAsJsonAsync("/api/mobile/account/select-trip", new SelectAccountTripDto(trip));
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var foreignApply = await control.PostAsJsonAsync(PlansPath + "/apply", apply, JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, foreignApply.StatusCode);
        await AssertOwnerAsync(control, other.UserId, otherTrip.TripId);

        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        db.ChangeTracker.Clear();
        var grant = await db.BuilderAccessGrants.SingleAsync(g => g.TripId == trip);
        var session = await db.AppUserSessions.SingleAsync(s => s.UserId == owner.UserId);
        switch (mode)
        {
            case "expired session": session.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1); break;
            case "expired pass": grant.ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1); break;
            case "revoked pass": grant.RevokedAtUtc = DateTimeOffset.UtcNow; break;
            case "read only": session.AccessMode = SessionAccessMode.BuilderReadOnly; break;
            default: throw new ArgumentOutOfRangeException(nameof(mode));
        }
        await db.SaveChangesAsync();
        using var denied = await first.PostAsJsonAsync(PlansPath + "/apply", apply, JsonOptions);
        Assert.Equal(mode == "expired session" ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, denied.StatusCode);
        using var write = await first.PostAsJsonAsync(ItemsPath,
            BetaEvents(request, 7)[0] with { ExpectedRevision = 1 }, JsonOptions);
        Assert.Contains(write.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized });
        Assert.False(await db.Reservations.AnyAsync(x => x.Type != ReservationType.Lodging));
        Assert.Empty(await db.PlanningApplicationReceipts.ToListAsync());
        Assert.All(await db.Trips.AsNoTracking().ToListAsync(), t => Assert.Equal(1, t.PlanRevision));
        Assert.Equal(otherTrip.TripId, (await ReadBetaScheduleAsync(control)).TripId);
    }
}
