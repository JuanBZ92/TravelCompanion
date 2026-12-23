extern alias Sync;

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using S = Sync::TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Tests;

internal sealed class MobileSyncFixture
{
    private static readonly DateOnly Day = new(2026, 1, 1);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public static ScheduleItemDto Item(string title, int hour) =>
        new(Guid.NewGuid(), null, ReservationType.Event, Day, new(hour, 0), null, null, title,
            "", "", "", "", "", null, null, null, null, null, null);

    public S.AuthSessionService Session { get; } = new();
    public S.OfflineCacheService Disk { get; } = new();
    public S.TravelCompanionApiClient Api { get; }
    public S.MobileSyncStateStore State { get; private set; } = null!;
    public S.MobileBootstrapStore Store { get; private set; } = null!;
    public S.OfflineMutationQueueService Queue { get; private set; } = null!;
    public S.OfflineSyncCoordinator Coordinator { get; private set; } = null!;
    public S.MobileDiscoverStore Discover { get; private set; } = null!;
    public S.FreeMapStore FreeMap { get; private set; } = null!;
    public ConcurrentQueue<TripScheduleDto> Observed { get; } = new();
    public int Downloads => Api.ScheduleRequests + Api.BootstrapRequests;

    private MobileSyncFixture(bool free)
    {
        if (free) Session.AccessMode = SessionAccessMode.FreeMapPreview;
        var destination = new DestinationSummaryDto(Guid.NewGuid(), "City", "city", "XX", "", "");
        Api = new()
        {
            State = new(new(!free, true, true, false, false), DateTimeOffset.UtcNow.AddDays(10), Session.CurrentTripId,
                destination.Id, destination.Slug, 10, 1, 0, 0, 0, AccessMode: Session.AccessMode),
            Bootstrap = new(DateTimeOffset.UtcNow, destination,
                new(Session.CurrentUserId!.Value, "test@example.invalid", "Test", [], [], [], []), [], [], Schedule(1))
        };
        Restart();
    }

    public static async Task<MobileSyncFixture> SeedAsync(bool free = false)
    {
        var f = new MobileSyncFixture(free);
        await f.State.CheckAsync(force: true);
        Assert.NotNull(await f.Store.RefreshAsync(f.Session.Token));
        Assert.Equal(2, f.Disk.Snapshots.Length);
        f.Api.Responses.Clear();
        return f;
    }

    public void Restart()
    {
        State = new(Api, Session, Disk, NullLogger<S.MobileSyncStateStore>.Instance);
        Store = new(Api, Session, Disk, State, NullLogger<S.MobileBootstrapStore>.Instance);
        Store.ScheduleUpdated += (_, args) => Observed.Enqueue(args.Schedule);
        var today = new S.MobileTodayStore();
        Queue = new(Disk, Api, Store, today, State, Session, NullLogger<S.OfflineMutationQueueService>.Instance);
        Discover = new();
        FreeMap = new();
        Coordinator = new(Queue, Session, Api, State, Store, Discover, today, FreeMap, new(), new(), new(),
            NullLogger<S.OfflineSyncCoordinator>.Instance);
    }

    public Task SyncAsync(CancellationToken ct = default) =>
        Coordinator.SynchronizeVersionsAsync(Session.Token, force: true, ct);

    public Task<Guid> EnqueueAsync(ScheduleItemDto item) =>
        Queue.EnqueueSaveItineraryItemAsync(new(item.RecommendationId ?? Guid.NewGuid(), item.Date,
            item.StartsAt, item.EndsAt, ExpectedTripId: Session.CurrentTripId));

    public TripScheduleDto Schedule(int revision, params ScheduleItemDto[] items) =>
        new(Session.CurrentTripId!.Value, "Test", "City", Day, Day, items, revision);

    public void Publish(int revision, params ScheduleItemDto[] items)
    {
        Api.State = Api.State with { ItineraryVersion = revision };
        Api.Bootstrap = Api.Bootstrap with { Schedule = Schedule(revision, items) };
    }

    public async Task AssertScheduleAsync(int revision, params ScheduleItemDto[] items)
    {
        void Check(TripScheduleDto? schedule)
        {
            Assert.NotNull(schedule);
            Assert.Equal(Session.CurrentTripId, schedule.TripId);
            Assert.Equal(revision, schedule.Revision);
            Assert.Equal(items, schedule.Items);
        }

        var snapshots = Disk.Snapshots;
        Assert.Equal(2, snapshots.Length);
        Assert.All(snapshots, x => Check(x.Schedule));
        Check((await Store.GetCachedAsync())?.Value.Schedule);
        Assert.NotEmpty(Observed);
        Assert.All(Observed, x => Assert.Equal(Session.CurrentTripId, x.TripId));
        Assert.Equal(Observed.Select(x => x.Revision).Order(), Observed.Select(x => x.Revision));
        Check(Observed.Last());
    }

    public async Task OverlapAsync(Func<Task<bool>> first, Func<Task<bool>> next, bool expected = true)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Disk.OnWrite(async count =>
        {
            if (count != 1) return;
            entered.SetResult();
            await release.Task.WaitAsync(Timeout);
        });
        Task<bool> firstWrite;
        Task<bool> nextWrite;
        try
        {
            firstWrite = first();
            await entered.Task.WaitAsync(Timeout);
            nextWrite = next();
        }
        finally { release.TrySetResult(); }
        var results = await Task.WhenAll(firstWrite, nextWrite).WaitAsync(Timeout);
        Assert.All(results, result => Assert.Equal(expected, result));
    }
}
