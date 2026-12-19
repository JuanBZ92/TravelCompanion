using System.Text.Json;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

public sealed class MobileItinerarySyncTests
{
    private readonly Guid trip = Guid.NewGuid();
    private readonly Guid destination = Guid.NewGuid();
    private readonly OfflineCacheService cache = new();

    [Theory]
    [InlineData(2, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 2)]
    [InlineData(null, 3)]
    [InlineData(3, null)]
    public async Task Not_modified_after_restart_retries_until_both_scoped_schedules_are_current(int? automatic, int? scoped)
    {
        var state = new MobileSyncStateDto(new(true, true, true, false, false), DateTimeOffset.UtcNow.AddHours(1),
            trip, destination, "city", 1, 2, 1, 1, 1);
        var before = MobileSyncCacheEntry.Observe(null, state, "first");
        var observed = MobileSyncCacheEntry.Observe(before, state with { ItineraryVersion = 3 }, "second");
        Assert.True(observed.Compare(state).ItineraryChanged);
        if (automatic.HasValue) await cache.SaveAsync("auto", Snapshot(automatic.Value));
        if (scoped.HasValue) await cache.SaveAsync("city", Snapshot(scoped.Value));

        var json = JsonSerializer.Serialize(observed);
        var restarted = JsonSerializer.Deserialize<MobileSyncCacheEntry>(json)!;
        var unchanged = restarted.Compare(restarted.State);
        var copies = new MobileBootstrapCopies("auto", "city");
        Assert.True(await copies.NeedsItineraryAsync(cache, unchanged.Current, default));
        Assert.True(await copies.SaveAsync(cache, Snapshot(3), new(), () => true, default));
        Assert.False(await copies.NeedsItineraryAsync(cache, unchanged.Current, default));

        Assert.True(await copies.SaveAsync(cache, Snapshot(4), new(), () => true, default));
        Assert.False(await copies.NeedsItineraryAsync(cache, unchanged.Current, default));
        await cache.SaveAsync("city", Snapshot(3));
        Assert.True(await copies.NeedsItineraryAsync(cache, unchanged.Current, default));
        await cache.SaveAsync("city", Snapshot(4));
        var localEdit = unchanged.Current with { ItineraryVersion = 4 };
        Assert.False(await copies.NeedsItineraryAsync(cache, localEdit, default));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task First_install_defers_to_screen_and_interrupted_pair_is_never_acknowledged(bool changedSession)
    {
        var state = new MobileSyncStateDto(new(true, true, true, false, false), DateTimeOffset.UtcNow.AddHours(1),
            trip, destination, "city", 1, 3, 1, 1, 1);
        var copies = new MobileBootstrapCopies("auto", "city");
        Assert.False(await copies.NeedsItineraryAsync(cache, state, default));
        var current = true;
        cache.BeforeSave = () =>
        {
            if (changedSession) current = false;
            if (cache.Writes == 2) throw new IOException("Second write failed");
            return Task.CompletedTask;
        };
        Task<bool> SaveAsync() => copies.SaveAsync(cache, Snapshot(3), new(), () => current, default);
        if (changedSession) Assert.False(await SaveAsync());
        else await Assert.ThrowsAsync<IOException>(SaveAsync);

        Assert.Single(cache.Entries);
        Assert.True(await copies.NeedsItineraryAsync(cache, state, default));
        var otherTrip = state with { TripId = Guid.NewGuid() };
        Assert.True(await copies.NeedsItineraryAsync(cache, otherTrip, default));
        Assert.False(await new MobileBootstrapCopies("other-auto", "other-city").NeedsItineraryAsync(cache, otherTrip, default));
    }

    [Theory]
    [InlineData("second-write", false)]
    [InlineData("second-write", true)]
    [InlineData("missing-item", false)]
    [InlineData("gap", false)]
    public async Task Confirmed_queue_write_is_removed_even_when_local_application_fails(string failure, bool free)
    {
        var f = await MobileSyncFixture.SeedAsync(free);
        var a = MobileSyncFixture.Item("A", 9);
        var b = MobileSyncFixture.Item("B", 11);
        var id = await f.EnqueueAsync(a);
        int revision = failure == "gap" ? 3 : 2;
        ScheduleItemDto[] items = failure == "gap" ? [a, b] : [a];
        f.Publish(revision, items);
        if (failure == "second-write")
            f.Disk.OnWrite(count => count == 2 ? throw new IOException("Synthetic interruption") : Task.CompletedTask);
        f.Api.SaveHandler = (_, _) => Task.FromResult<SaveItineraryItemResponse?>(
            new(true, "", failure == "missing-item" ? null : a, revision));

        var replay = await f.Queue.ReplayPendingAsync(f.Session.Token);
        Assert.Equal(1, replay.Total);
        Assert.Equal(1, replay.Succeeded);
        Assert.Equal(0, replay.Failed);
        Assert.Equal(0, await f.Queue.GetPendingCountAsync());
        Assert.Equal(1, (await f.State.GetCachedStateAsync())!.ItineraryVersion);
        Assert.Empty(f.Observed);
        await f.State.CheckAsync(force: true);
        f.Restart();
        await f.SyncAsync();
        await f.AssertScheduleAsync(revision, items);
        f.Restart();
        await f.Coordinator.SynchronizeAsync();
        await f.SyncAsync();
        Assert.Equal(id, Assert.Single(f.Api.Saves).ClientMutationId);
        Assert.Equal(new[] { 200, 304, 304 }, f.Api.Responses);
        Assert.Equal(free ? 0 : 1, f.Api.ScheduleRequests);
        Assert.Equal(free ? 2 : 1, f.Api.BootstrapRequests);
    }

    [Fact]
    public async Task Trip_changed_while_posting_never_receives_the_previous_trips_item_or_acknowledgement()
    {
        var f = await MobileSyncFixture.SeedAsync();
        var a = MobileSyncFixture.Item("A", 9);
        var firstTrip = f.Session.CurrentTripId;
        await f.EnqueueAsync(a);
        f.Api.SaveHandler = async (_, _) =>
        {
            f.Session.CurrentTripId = Guid.NewGuid();
            f.Session.ContextVersion++;
            f.Api.State = f.Api.State with { TripId = f.Session.CurrentTripId };
            f.Publish(1);
            await f.State.CheckAsync(force: true);
            Assert.NotNull(await f.Store.RefreshAsync(f.Session.Token));
            return new(true, "", a, 2);
        };
        await f.Queue.ReplayPendingAsync(f.Session.Token);
        var state = await f.State.GetCachedStateAsync();
        Assert.Equal(f.Session.CurrentTripId, state!.TripId);
        Assert.Equal(1, state.ItineraryVersion);
        Assert.Empty((await f.Store.GetCachedAsync())!.Value.Schedule!.Items);
        Assert.Empty(f.Observed);

        f.Session.CurrentTripId = firstTrip;
        f.Session.ContextVersion++;
        f.Restart();
        Assert.Equal(0, await f.Queue.GetPendingCountAsync());
        Assert.Equal(firstTrip, Assert.Single(f.Api.Saves).ExpectedTripId);
    }

    [Fact]
    public async Task Cancellation_after_confirmation_keeps_only_the_unsubmitted_part_of_the_day()
    {
        var f = await MobileSyncFixture.SeedAsync();
        var a = MobileSyncFixture.Item("A", 9);
        var b = MobileSyncFixture.Item("B", 11);
        var first = await f.EnqueueAsync(a);
        var second = await f.EnqueueAsync(b);
        using var cts = new CancellationTokenSource();
        f.Api.SaveHandler = (_, _) =>
        {
            cts.Cancel();
            return Task.FromResult<SaveItineraryItemResponse?>(new(true, "", a, 2));
        };
        try { await f.Queue.ReplayPendingAsync(f.Session.Token, cts.Token); }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        Assert.Equal(first, Assert.Single(f.Api.Saves).ClientMutationId);

        f.Restart();
        Assert.Equal(1, await f.Queue.GetPendingCountAsync());
        f.Api.SaveHandler = (_, _) => Task.FromResult<SaveItineraryItemResponse?>(new(true, "", b, 3));
        f.Publish(3, a, b);
        await f.Coordinator.SynchronizeAsync();
        await f.SyncAsync();
        Assert.Equal(new Guid?[] { first, second }, f.Api.Saves.Select(x => x.ClientMutationId));
        Assert.Equal(0, await f.Queue.GetPendingCountAsync());
        await f.AssertScheduleAsync(3, a, b);
    }

    [Theory]
    [InlineData("false")]
    [InlineData("error")]
    [InlineData("cancelled")]
    [InlineData("no-item")]
    [InlineData("no-revision")]
    public async Task Partial_day_with_matching_revision_still_needs_one_read_after_close(string failure)
    {
        var f = await MobileSyncFixture.SeedAsync();
        var a = MobileSyncFixture.Item("A", 9);
        var b = MobileSyncFixture.Item("B", 11);
        // A previous response populated both snapshots with only the first stop.
        Assert.True(await f.Store.UpsertScheduleItemAsync(a, 2));
        f.Publish(2, a, b);
        Func<Task<bool>>? apply = failure switch
        {
            "false" => () => Task.FromResult(false),
            "error" => () => throw new IOException("Synthetic cache error"),
            "cancelled" => () => Task.FromCanceled<bool>(new CancellationToken(true)),
            _ => null
        };
        await f.Store.ApplyConfirmedAsync(f.Session.ContextVersion, failure == "no-revision" ? null : 2, apply);
        Assert.Equal(1, (await f.State.GetCachedStateAsync())!.ItineraryVersion);
        await f.AssertScheduleAsync(2, a);
        await f.State.CheckAsync(force: true);
        f.Restart();
        await f.SyncAsync();
        await f.AssertScheduleAsync(2, a, b);
        f.Restart();
        await f.SyncAsync();
        Assert.Equal(new[] { 200, 304, 304 }, f.Api.Responses);
        Assert.Equal(1, f.Api.ScheduleRequests);
        Assert.Empty(f.Api.Saves);
    }

    [Fact]
    public async Task One_planner_receipt_publishes_the_whole_revision_and_preserves_existing_items_on_replay()
    {
        var f = await MobileSyncFixture.SeedAsync();
        var existing = MobileSyncFixture.Item("Train", 9);
        var a = MobileSyncFixture.Item("Museum", 11);
        var b = MobileSyncFixture.Item("Garden", 14);
        Assert.True(await f.Store.UpsertScheduleItemAsync(existing, 2));
        f.Observed.Clear();

        Task ConfirmAsync() => f.Store.ApplyConfirmedAsync(f.Session.ContextVersion, 3,
            () => f.Store.UpsertScheduleItemsAsync([a, b], 3));
        await ConfirmAsync();
        var published = Assert.Single(f.Observed);
        Assert.Equal(3, published.Revision);
        Assert.Equal(new[] { existing, a, b }, published.Items);
        await ConfirmAsync();
        await f.AssertScheduleAsync(3, existing, a, b);
    }

    [Fact]
    public async Task Delayed_acknowledgement_does_not_lower_a_more_recent_applied_version()
    {
        var f = await MobileSyncFixture.SeedAsync();
        var a = MobileSyncFixture.Item("A", 9);
        var b = MobileSyncFixture.Item("B", 11);
        var context = f.Session.ContextVersion;
        int? newerVersion = null;
        await f.Store.ApplyConfirmedAsync(context, 2, async () =>
        {
            if (!await f.Store.UpsertScheduleItemAsync(a, 2)) return false;
            await f.Store.ApplyConfirmedAsync(context, 3, () => f.Store.UpsertScheduleItemAsync(b, 3));
            newerVersion = (await f.State.GetCachedStateAsync())!.ItineraryVersion;
            return true;
        }).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(3, newerVersion);
        Assert.Equal(3, (await f.State.GetCachedStateAsync())!.ItineraryVersion);
        f.Publish(3, a, b);
        f.Restart();
        await f.SyncAsync();
        await f.AssertScheduleAsync(3, a, b);
        Assert.Equal(1, f.Downloads);
    }

    [Fact]
    public async Task Trip_changed_after_both_writes_but_before_acknowledgement_is_untouched()
    {
        var f = await MobileSyncFixture.SeedAsync();
        var a = MobileSyncFixture.Item("A", 9);
        var oldTrip = f.Session.CurrentTripId;
        await f.Store.ApplyConfirmedAsync(f.Session.ContextVersion, 2, async () =>
        {
            if (!await f.Store.UpsertScheduleItemAsync(a, 2)) return false;
            f.Session.CurrentTripId = Guid.NewGuid();
            f.Session.ContextVersion++;
            f.Api.State = f.Api.State with { TripId = f.Session.CurrentTripId };
            await f.State.CheckAsync(force: true);
            return true;
        });
        Assert.NotEqual(oldTrip, f.Session.CurrentTripId);
        var current = await f.State.GetCachedStateAsync();
        Assert.Equal(f.Session.CurrentTripId, current!.TripId);
        Assert.Equal(1, current.ItineraryVersion);
        Assert.Null(await f.Store.GetCachedAsync());
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task Confirmed_day_is_published_once_only_if_all_revisions_are_contiguous(int lastRevision)
    {
        var f = await MobileSyncFixture.SeedAsync();
        var a = MobileSyncFixture.Item("A", 9);
        var b = MobileSyncFixture.Item("B", 11);
        var other = MobileSyncFixture.Item("Other client", 10);
        var contiguous = lastRevision == 3;
        ScheduleItemDto[] expected = contiguous ? [a, b] : [a, other, b];
        f.Publish(lastRevision, expected);
        bool? applied = null;
        await f.Store.ApplyConfirmedAsync(f.Session.ContextVersion, lastRevision, async () =>
        {
            var result = await f.Store.ApplyConfirmedBatchAsync([a, b], [2, lastRevision]);
            applied = result;
            return result;
        });
        Assert.Equal(contiguous, applied);
        Assert.Equal(contiguous ? 3 : 1, (await f.State.GetCachedStateAsync())!.ItineraryVersion);
        if (contiguous) await f.AssertScheduleAsync(3, a, b);
        else
        {
            Assert.Empty(f.Observed);
            Assert.All(f.Disk.Snapshots, x => Assert.Empty(x.Schedule!.Items));
        }

        await f.State.CheckAsync(force: true);
        f.Restart();
        await f.SyncAsync();
        await f.AssertScheduleAsync(lastRevision, expected);
        Assert.Single(f.Observed);
        Assert.Equal(new[] { 200, 304 }, f.Api.Responses);
        Assert.Equal(contiguous ? 0 : 1, f.Api.ScheduleRequests);
    }

    [Fact]
    public async Task Lost_response_reuses_mutation_id_after_restart_then_stops_posting()
    {
        var f = await MobileSyncFixture.SeedAsync();
        var a = MobileSyncFixture.Item("A", 9);
        var mutation = await f.EnqueueAsync(a);
        f.Api.SaveHandler = (_, _) =>
        {
            f.Publish(2, a);
            throw new HttpRequestException("Synthetic lost acknowledgement");
        };
        var first = await f.Queue.ReplayPendingAsync(f.Session.Token);
        Assert.Equal(1, first.Failed);
        f.Restart();
        Assert.Equal(1, await f.Queue.GetPendingCountAsync());
        Assert.NotNull(await f.Store.GetCachedAsync());
        f.Api.SaveHandler = (_, _) => Task.FromResult<SaveItineraryItemResponse?>(new(true, "", a, 2));
        var second = await f.Coordinator.SynchronizeAsync();
        Assert.Equal(1, second.Succeeded);
        Assert.Equal(2, (await f.State.GetCachedStateAsync())!.ItineraryVersion);
        f.Restart();
        await f.Coordinator.SynchronizeAsync();
        await f.SyncAsync();
        Assert.Equal(0, await f.Queue.GetPendingCountAsync());
        Assert.Equal(2, f.Api.Saves.Count);
        Assert.All(f.Api.Saves, request => Assert.Equal(mutation, request.ClientMutationId));
        Assert.Equal(f.Api.Saves[0], f.Api.Saves[1]);
        await f.AssertScheduleAsync(2, a);
        Assert.Equal(1, f.Downloads);
    }

    [Theory]
    [InlineData(304)]
    [InlineData(200)]
    public async Task Late_sync_response_preserves_the_applied_revision_and_other_domains(int status)
    {
        var f = await MobileSyncFixture.SeedAsync();
        var a = MobileSyncFixture.Item("A", 9);
        if (status == 200)
            f.Api.State = f.Api.State with { CatalogVersion = 11, DocumentsVersion = 8, FreeCatalogVersion = 7 };
        var beforeEdit = f.Api.State;
        var timeout = TimeSpan.FromSeconds(10);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.BeforeSyncResponse = () =>
        {
            entered.SetResult();
            return release.Task.WaitAsync(timeout);
        };
        var check = f.State.CheckAsync(force: true);
        try
        {
            await entered.Task.WaitAsync(timeout);
            Assert.Equal(status, Assert.Single(f.Api.Responses));
            f.Publish(2, a);
            await f.Store.ApplyConfirmedAsync(f.Session.ContextVersion, 2,
                () => f.Store.UpsertScheduleItemAsync(a, 2)).WaitAsync(timeout);
            Assert.Equal(2, (await f.State.GetCachedStateAsync())!.ItineraryVersion);
        }
        finally
        {
            f.Api.BeforeSyncResponse = null;
            release.TrySetResult();
        }
        var comparison = await check.WaitAsync(timeout);
        var expected = beforeEdit with { ItineraryVersion = 2 };
        Assert.Equal(expected, comparison!.Current);
        Assert.Equal(status == 200, comparison.CatalogChanged);
        Assert.Equal(status == 200, comparison.DocumentsChanged);
        Assert.Equal(status == 200, comparison.FreeCatalogChanged);
        f.Restart();
        Assert.Equal(expected, await f.State.GetCachedStateAsync());
        await f.SyncAsync();
        Assert.Null(f.Api.LastSyncETag);
        await f.AssertScheduleAsync(2, a);
        Assert.Equal(1, f.Downloads);
    }

    [Fact]
    public async Task Late_not_modified_does_not_restore_an_acknowledged_catalog_flag()
    {
        var f = await MobileSyncFixture.SeedAsync();
        f.Api.State = f.Api.State with { CatalogVersion = 11 };
        Assert.True((await f.State.CheckAsync(force: true))!.CatalogChanged);
        f.Api.BeforeSyncResponse = () => f.State.AcknowledgeCatalogAsync(
            f.Api.State, f.Session.ContextVersion, CancellationToken.None);
        var comparison = await f.State.CheckAsync(force: true).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(new[] { 200, 304 }, f.Api.Responses);
        Assert.False(comparison!.CatalogChanged);
        f.Restart();
        Assert.False((await f.State.CheckAsync())!.CatalogChanged);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Inflight_response_is_discarded_on_account_or_trip_switch(bool account)
    {
        var f = await MobileSyncFixture.SeedAsync();
        f.Publish(2, MobileSyncFixture.Item("A", 9));
        f.Api.BeforeSyncResponse = () =>
        {
            if (account) f.Session.CurrentUserId = Guid.NewGuid();
            else f.Session.CurrentTripId = Guid.NewGuid();
            f.Session.ContextVersion++;
            return Task.CompletedTask;
        };
        Assert.Null(await f.State.CheckAsync(force: true));
        f.Restart();
        Assert.Null(await f.State.GetCachedStateAsync());
    }

    [Fact]
    public async Task Expired_trial_without_visible_trip_does_not_inherit_the_previous_revision()
    {
        var f = await MobileSyncFixture.SeedAsync(free: true);
        f.Api.State = f.Api.State with
        {
            TripId = null,
            ItineraryVersion = 0,
            TrialAccess = new(true, TrialAccessState.Expired, null, null, 0, 0, "EUR", null)
        };
        var comparison = await f.State.CheckAsync(force: true);
        Assert.Equal(f.Api.State, comparison!.Current);
        f.Restart();
        Assert.Equal(f.Api.State, await f.State.GetCachedStateAsync());
    }

    private MobileBootstrapDto Snapshot(int revision)
    {
        var date = new DateOnly(2026, 1, 1);
        return new(DateTimeOffset.UtcNow, new(destination, "City", "city", "JP", "", ""),
            new(Guid.NewGuid(), "review@example.invalid", "Review", [], [], [], []), [], [],
            new(trip, "Review", "City", date, date, [], Revision: revision));
    }
}
