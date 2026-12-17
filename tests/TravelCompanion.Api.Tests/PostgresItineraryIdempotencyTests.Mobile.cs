extern alias Sync;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Api.Controllers;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using S = Sync::TravelCompanion.Mobile.Services;

namespace TravelCompanion.Api.Tests;

public sealed partial class PostgresItineraryIdempotencyTests
{
    [PostgresFact]
    public async Task Two_devices_converge_after_lost_response_restart_and_replay_of_the_same_key()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        var fixture = new ItineraryRace(database);
        await fixture.SeedAsync();
        await using var setup = fixture.OpenWriter();
        var destination = await setup.Destinations.AsNoTracking().SingleAsync();
        var (_, token) = await new UserSessionService(setup).CreateSessionAsync(fixture.Owner,
            tripId: fixture.TripId, accessMode: SessionAccessMode.Builder);

        async Task<TripScheduleDto> ReadSchedule()
        {
            await using var db = database.Open();
            var http = new DefaultHttpContext();
            http.Request.Headers.Authorization = $"Bearer {token}";
            var controller = new UsersController(db, new(db), new UserProfileService(db))
                { ControllerContext = new() { HttpContext = http } };
            var result = await controller.GetMySchedule(default);
            return Assert.IsType<TripScheduleDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
        }

        var initial = await ReadSchedule();
        var dropFirstResponse = true;
        async Task<SaveItineraryItemResponse?> Send(SaveItineraryItemRequest request, CancellationToken ct)
        {
            await using var writer = fixture.OpenWriter();
            var response = await fixture.SaveAsync(writer, request, ct);
            Assert.True(response.Saved);
            if (!dropFirstResponse) return response;
            dropFirstResponse = false;
            throw new IOException("Synthetic lost acknowledgement after commit");
        }

        var clients = Enumerable.Range(0, 2).Select(_ => new
        {
            Session = new S.AuthSessionService { CurrentUserId = fixture.Owner.Id, CurrentTripId = fixture.TripId },
            Disk = new S.OfflineCacheService(),
            Api = new S.TravelCompanionApiClient
            {
                SaveHandler = Send,
                State = new(new(true, true, true, false, false), DateTimeOffset.UtcNow.AddDays(1), fixture.TripId,
                    destination.Id, destination.Slug, 1, initial.Revision, 0, 0, 0),
                Bootstrap = new(DateTimeOffset.UtcNow,
                    new(destination.Id, destination.Name, destination.Slug, "XX", "", ""),
                    new(fixture.Owner.Id, fixture.Owner.Email, "Test", [], [], [], []), [], [], initial)
            }
        }).ToArray();

        (S.MobileSyncStateStore State, S.MobileBootstrapStore Store, S.OfflineMutationQueueService Queue,
            S.OfflineSyncCoordinator Sync) Start(int index)
        {
            var c = clients[index];
            var state = new S.MobileSyncStateStore(c.Api, c.Session, c.Disk, NullLogger<S.MobileSyncStateStore>.Instance);
            var store = new S.MobileBootstrapStore(c.Api, c.Session, c.Disk, state, NullLogger<S.MobileBootstrapStore>.Instance);
            var queue = new S.OfflineMutationQueueService(c.Disk, c.Api, store, new(), state, c.Session,
                NullLogger<S.OfflineMutationQueueService>.Instance);
            return (state, store, queue, new(queue, c.Session, c.Api, state, store, new(), new(), new(), new(), new(), new(),
                NullLogger<S.OfflineSyncCoordinator>.Instance));
        }

        for (var i = 0; i < clients.Length; i++)
        {
            var instance = Start(i);
            await instance.State.CheckAsync(true);
            Assert.NotNull(await instance.Store.RefreshAsync(clients[i].Session.Token));
            await instance.Queue.EnqueueSaveItineraryItemAsync(i == 0 ? fixture.First : fixture.Second);
            var result = await instance.Queue.ReplayPendingAsync(clients[i].Session.Token);
            Assert.Equal(i, result.Succeeded);
        }

        var restarted = Start(0);
        Assert.Equal(1, (await restarted.Queue.ReplayPendingAsync(clients[0].Session.Token)).Succeeded);
        Assert.Equal(2, clients[0].Api.Saves.Count);
        Assert.All(clients[0].Api.Saves, x => Assert.Equal(fixture.First.ClientMutationId, x.ClientMutationId));
        Assert.Single(clients[1].Api.Saves);
        var canonical = await ReadSchedule();
        Assert.Equal(2, canonical.Revision);
        Assert.Equal(2, canonical.Items.Count);
        Assert.Equal(2, await setup.RecommendationInteractionSignals.CountAsync());
        for (var i = 0; i < clients.Length; i++)
        {
            var c = clients[i];
            c.Api.State = c.Api.State with { ItineraryVersion = canonical.Revision };
            c.Api.Bootstrap = c.Api.Bootstrap with { Schedule = canonical };
            await Start(i).State.CheckAsync(true); // Persist the ETag, then stop before applying it.
            await Start(i).Sync.SynchronizeVersionsAsync(c.Session.Token, true);
            await Start(i).Sync.SynchronizeVersionsAsync(c.Session.Token, true);
            Assert.Equal(304, c.Api.Responses.Last());
            Assert.Equal(1, c.Api.ScheduleRequests);
            Assert.Equal(0, await Start(i).Queue.GetPendingCountAsync());
            Assert.Equal(2, c.Disk.Snapshots.Length);
            Assert.All(c.Disk.Snapshots, x =>
            {
                Assert.Equal(canonical.Revision, x.Schedule!.Revision);
                Assert.Equal(canonical.Items.ToArray(), x.Schedule.Items.ToArray());
            });
        }
    }
}
