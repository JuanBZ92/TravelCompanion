extern alias Sync;

using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using Fixture = TravelCompanion.Mobile.Tests.MobileSyncFixture;
using S = Sync::TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Tests;

public sealed class MobileBootstrapConcurrencyTests
{
    private static readonly ScheduleItemDto A = Fixture.Item("A", 9);
    private static readonly ScheduleItemDto B = Fixture.Item("B", 11);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Language_switch_recovers_only_the_same_trip_and_never_its_catalog_or_permissions(bool free)
    {
        var f = await Fixture.SeedAsync(free);
        var id = f.Session.CurrentUserId!.Value;
        var trip = f.Session.CurrentTripId!.Value;
        var key = $"mobile-bootstrap-{f.Session.CatalogCachePrefix}auto-trip-{trip}-{id}";
        await f.Disk.DeleteAsync(key);
        f.Restart();
        var other = f.Api.Bootstrap with
        {
            Schedule = f.Schedule(3, A),
            Entitlements = f.Api.Bootstrap.Entitlements with { AccessLevels = [ContentAccessLevel.Subscription] },
            Recommendations = [new(Guid.NewGuid(), Guid.NewGuid(), "Other language", "Cafe", "Kyoto",
                "", [], "", 35, 135, 60, null, null, ContentAccessLevel.Free, [], null)]
        };
        f.Disk.OtherLanguage[key] = other;
        var current = await f.Store.GetCachedTripAsync();
        Assert.Equal(3, current?.Schedule?.Revision);
        Assert.Equal(A.Id, Assert.Single(current!.Value.Schedule!.Items).Id);
        Assert.Empty(current.Value.Recommendations);
        Assert.Null(await f.Store.GetCachedAsync());
        Assert.Null(f.Store.CurrentEntitlements);
        Assert.False(f.Store.HasFreshSnapshot());
        f.Disk.OtherLanguage[key] = other with { Schedule = other.Schedule! with { TripId = Guid.NewGuid() } };
        Assert.Null(await f.Store.GetCachedTripAsync());
        f.Disk.OtherLanguage[key] = other with { Entitlements = other.Entitlements with { UserId = Guid.NewGuid() } };
        Assert.Null(await f.Store.GetCachedTripAsync());
        f.Disk.OtherLanguage[key] = other;
        f.Session.TrialRevoked = true;
        Assert.Null(await f.Store.GetCachedTripAsync());
    }

    [Theory]
    [InlineData(1, 3, 3)]
    [InlineData(4, 3, 4)]
    [InlineData(3, 3, 3)]
    public async Task Localized_schedules_use_the_highest_revision_and_prefer_local_on_tie(int local, int other, int expected)
    {
        var f = await Fixture.SeedAsync();
        Assert.True(await f.Store.ReplaceScheduleAsync(f.Schedule(local, A)));
        var key = $"mobile-bootstrap-auto-trip-{f.Session.CurrentTripId}-{f.Session.CurrentUserId}";
        f.Disk.OtherLanguage[key] = f.Api.Bootstrap with { Schedule = f.Schedule(other, B) };
        var chosen = await f.Store.GetCachedTripAsync();
        Assert.Equal(expected, chosen?.Schedule?.Revision);
        Assert.Equal(local >= other ? A.Id : B.Id, Assert.Single(chosen!.Value.Schedule!.Items).Id);
        Assert.Equal(local, (await f.Store.GetCachedAsync())?.Value.Schedule?.Revision);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Consecutive_additions_reach_both_copies_memory_and_observer(bool overlap)
    {
        var f = await Fixture.SeedAsync();
        Task<bool> First() => f.Store.UpsertScheduleItemAsync(A, 2);
        Task<bool> Next() => f.Store.UpsertScheduleItemAsync(B, 3);
        if (overlap)
            await f.OverlapAsync(First, Next);
        else
        {
            Assert.True(await First());
            Assert.True(await Next());
        }
        await f.AssertScheduleAsync(3, A, B);
        f.Publish(3, A, B);
        await f.SyncAsync();
        f.Restart();
        await f.SyncAsync();
        Assert.Equal(new[] { 200, 304 }, f.Api.Responses);
        Assert.Equal(1, f.Downloads);
    }

    [Theory]
    [InlineData("edit")]
    [InlineData("delete")]
    [InlineData("batch")]
    [InlineData("replace")]
    [InlineData("rebind")]
    public async Task Queued_changes_compose_against_last_saved_schedule(string action)
    {
        var f = await Fixture.SeedAsync();
        var edited = A with { Title = "edited" };
        var c = Fixture.Item("C", 13);
        if (action is "edit" or "delete")
            Assert.True(await f.Store.ReplaceScheduleAsync(f.Schedule(1, A)));
        Task<bool> First() => action switch
        {
            "replace" => f.Store.ReplaceScheduleAsync(f.Schedule(2, A)),
            "rebind" => f.Store.RebindTripAsync(f.Schedule(2, A)),
            "edit" or "delete" => f.Store.UpsertScheduleItemAsync(B, 2),
            _ => f.Store.UpsertScheduleItemAsync(A, 2)
        };
        Task<bool> Next() => action switch
        {
            "edit" => f.Store.UpsertScheduleItemAsync(edited, 3),
            "delete" => f.Store.RemoveScheduleItemAsync(A.Id, 3),
            "batch" => f.Store.UpsertScheduleItemsAsync([B, c], 3),
            _ => f.Store.UpsertScheduleItemAsync(B, 3)
        };
        await f.OverlapAsync(First, Next);
        await f.AssertScheduleAsync(3, action switch
        {
            "edit" => [edited, B],
            "delete" => [B],
            "batch" => [A, B, c],
            _ => [A, B]
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Catalog_and_agenda_survive_either_arrival_order(bool catalogFirst)
    {
        var f = await Fixture.SeedAsync();
        var destination = f.Api.Bootstrap.Destination with { Name = "Updated" };
        Task<bool> Catalog() => f.Store.ApplyCatalogAsync(new(DateTimeOffset.UtcNow, destination, []), []);
        Task<bool> Add() => f.Store.UpsertScheduleItemAsync(A, 2);
        if (catalogFirst) await f.OverlapAsync(Catalog, Add);
        else await f.OverlapAsync(Add, Catalog);
        await f.AssertScheduleAsync(2, A);
        Assert.All(f.Disk.Snapshots, x => Assert.Equal(destination.Name, x.Destination.Name));
        Assert.Equal(destination.Name, (await f.Store.GetCachedAsync())!.Value.Destination.Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_gap_cannot_acknowledge_missing_changes_even_after_restart(bool batch)
    {
        var f = await Fixture.SeedAsync();
        f.Publish(3, A, B);
        bool applied = batch
            ? await f.Store.UpsertScheduleItemsAsync([A, B], 3)
            : await f.Store.UpsertScheduleItemAsync(B, 3);
        Assert.False(applied);
        Assert.Empty(f.Observed);
        Assert.All(f.Disk.Snapshots, x => Assert.Equal(1, x.Schedule!.Revision));
        if (!batch) await f.Store.UpsertScheduleItemAsync(A, 2);
        await f.State.CheckAsync(force: true);
        f.Restart();
        await f.SyncAsync();
        await f.AssertScheduleAsync(3, A, B);
        f.Restart();
        await f.SyncAsync();
        Assert.Equal(new[] { 200, 304, 304 }, f.Api.Responses);
        Assert.Equal(2, f.Downloads);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    [InlineData(null)]
    public async Task Uncertain_delta_requires_repair_even_when_both_revisions_match(int? revision)
    {
        var f = await Fixture.SeedAsync();
        Assert.True(await f.Store.UpsertScheduleItemAsync(B, 2));
        f.Publish(2, A, B);
        Assert.False(await f.Store.UpsertScheduleItemAsync(A, revision));
        await f.AssertScheduleAsync(2, B);
        f.Api.ScheduleUnavailable = true;
        await f.SyncAsync();
        f.Restart();
        f.Api.ScheduleUnavailable = false;
        await f.SyncAsync();
        await f.AssertScheduleAsync(2, A, B);
        f.Restart();
        await f.SyncAsync();
        Assert.Equal(new[] { 200, 304, 304 }, f.Api.Responses);
        Assert.Equal(2, f.Api.ScheduleRequests);
    }

    [Fact]
    public async Task Exact_replay_neither_duplicates_nor_requires_repair()
    {
        var f = await Fixture.SeedAsync();
        Assert.True(await f.Store.UpsertScheduleItemAsync(A, 2));
        Assert.True(await f.Store.UpsertScheduleItemAsync(A with { }, 2));
        f.Publish(2, A);
        f.Restart();
        await f.SyncAsync();
        await f.AssertScheduleAsync(2, A);
        Assert.Equal(1, f.Downloads);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Interrupted_second_snapshot_is_repaired_on_not_modified(bool cancel)
    {
        var f = await Fixture.SeedAsync();
        f.Publish(2, A);
        using var cts = new CancellationTokenSource();
        f.Disk.OnWrite(count =>
        {
            if (count == 2)
            {
                if (!cancel) throw new IOException("Synthetic interruption");
                cts.Cancel();
            }
            return Task.CompletedTask;
        });
        if (cancel)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.SyncAsync(cts.Token));
        else
            await Assert.ThrowsAsync<IOException>(() => f.SyncAsync(cts.Token));
        Assert.Empty(f.Observed);
        Assert.Equal(new[] { 1, 2 }, f.Disk.Snapshots.Select(x => x.Schedule!.Revision).Order());
        f.Restart();
        await f.SyncAsync();
        await f.AssertScheduleAsync(2, A);
        f.Restart();
        await f.SyncAsync();
        Assert.Equal(new[] { 200, 304, 304 }, f.Api.Responses);
        Assert.Equal(2, f.Api.ScheduleRequests);
    }

    [Fact]
    public async Task Explicit_canonical_read_repairs_legacy_incomplete_snapshot_at_same_revision()
    {
        var f = await Fixture.SeedAsync();
        f.Publish(3, B);
        await f.State.CheckAsync(force: true);
        Assert.NotNull(await f.Store.RefreshAsync(f.Session.Token));
        f.Restart();
        f.Publish(3, A, B);
        await f.SyncAsync();
        Assert.Equal(0, f.Api.ScheduleRequests);
        Assert.All(f.Disk.Snapshots, x => Assert.Equal(B, Assert.Single(x.Schedule!.Items)));
        await f.Store.RefreshItineraryAsync(f.Session.Token, f.Api.State, CancellationToken.None);
        await f.AssertScheduleAsync(3, A, B);
        await f.SyncAsync();
        Assert.Equal(1, f.Api.ScheduleRequests);
    }

    [Fact]
    public async Task Network_read_in_flight_neither_blocks_nor_rolls_back_a_newer_edit()
    {
        var f = await Fixture.SeedAsync();
        f.Api.BeforeScheduleResponse = async () =>
            Assert.True(await f.Store.UpsertScheduleItemAsync(A, 2).WaitAsync(Timeout));
        await f.Store.RefreshItineraryAsync(f.Session.Token, f.Api.State, CancellationToken.None);
        Assert.Equal(1, f.Api.ScheduleRequests);
        Assert.False(await f.Store.ReplaceScheduleAsync(f.Schedule(1)));
        await f.AssertScheduleAsync(2, A);
    }

    [Theory]
    [InlineData("stable", false)]
    [InlineData("stable", true)]
    [InlineData("account", false)]
    [InlineData("account", true)]
    [InlineData("trip", false)]
    [InlineData("trip", true)]
    [InlineData("session", false)]
    [InlineData("session", true)]
    public async Task Late_itinerary_response_only_reaches_its_original_context(string change, bool full)
    {
        var f = await Fixture.SeedAsync();
        if (full) await f.Store.ClearUserCacheAsync(f.Session.CurrentUserId);
        f.Publish(9, A); // Newer than B, so the revision check alone cannot protect B.
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task HoldResponse()
        {
            entered.SetResult();
            return release.Task.WaitAsync(Timeout);
        }
        if (full) f.Api.BeforeBootstrapResponse = HoldResponse;
        else f.Api.BeforeScheduleResponse = HoldResponse;

        var pending = f.Store.RefreshItineraryAsync(f.Session.Token, f.Api.State, CancellationToken.None);
        await entered.Task.WaitAsync(Timeout);
        // The offline preparation path can also be waiting on this same bootstrap.
        var preparation = full ? f.Store.RefreshResultAsync(f.Session.Token) : null;
        if (change != "stable") await LoadNextContextAsync(f, change);
        release.SetResult();
        await pending.WaitAsync(Timeout);
        if (preparation is not null)
        {
            var result = await preparation.WaitAsync(Timeout);
            Assert.Equal(change == "stable", result.IsSuccess);
            if (change != "stable") Assert.Null(result.Value);
        }
        if (change == "stable") await f.AssertScheduleAsync(9, A);
        else await AssertNextContextAsync(f);
    }

    [Theory]
    [InlineData("stable")]
    [InlineData("account")]
    [InlineData("trip")]
    [InlineData("session")]
    public async Task Late_unauthorized_bootstrap_expires_only_the_original_session(string change)
    {
        var f = await Fixture.SeedAsync();
        f.Api.BootstrapStatus = S.ApiCallStatus.Unauthorized;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.BeforeBootstrapResponse = () => release.Task.WaitAsync(Timeout);
        var pending = f.Store.RefreshResultAsync(f.Session.Token);
        Assert.False(pending.IsCompleted);
        if (change != "stable") await LoadNextContextAsync(f, change);
        release.SetResult();
        Assert.True((await pending.WaitAsync(Timeout)).IsUnauthorized);
        Assert.Equal(change != "stable", f.Session.HasKnownValidAccess);
        if (change != "stable") await AssertNextContextAsync(f);
    }

    private static async Task LoadNextContextAsync(Fixture f, string change)
    {
        f.Api.BeforeBootstrapResponse = null;
        f.Api.BootstrapStatus = S.ApiCallStatus.Success;
        if (change == "account")
        {
            await f.Store.ClearUserCacheAsync(f.Session.CurrentUserId);
            f.Session.CurrentUserId = Guid.NewGuid();
        }
        if (change is "account" or "trip") f.Session.CurrentTripId = Guid.NewGuid();
        f.Session.Token = "synthetic-b";
        f.Session.ContextVersion++;
        f.Api.State = f.Api.State with { TripId = f.Session.CurrentTripId };
        f.Api.Bootstrap = f.Api.Bootstrap with
        {
            Entitlements = f.Api.Bootstrap.Entitlements with { UserId = f.Session.CurrentUserId!.Value }
        };
        // Load B without editing it. An edit would invalidate every older refresh,
        // hiding whether the session/trip checks reject A by themselves.
        f.Publish(3, B);
        Assert.NotNull(await f.Store.RefreshAsync(f.Session.Token).WaitAsync(Timeout));
    }

    private static async Task AssertNextContextAsync(Fixture f)
    {
        Assert.Empty(f.Observed);
        Assert.DoesNotContain(f.Disk.Snapshots, x => x.Schedule!.Items.Any(item => item.Id == A.Id));
        Assert.Equal(2, f.Disk.Snapshots.Count(x => x.Schedule!.TripId == f.Session.CurrentTripId));
        await CheckCopyAsync(null);
        f.Restart();
        await CheckCopyAsync(f.Api.Bootstrap.Destination.Slug);
        f.Restart();
        await CheckCopyAsync(null);

        async Task CheckCopyAsync(string? scope)
        {
            var copy = await f.Store.GetCachedAsync(scope);
            Assert.NotNull(copy);
            var cached = copy.Value;
            Assert.Equal(f.Session.CurrentUserId, cached.Entitlements.UserId);
            Assert.Equal(f.Session.CurrentTripId, cached.Schedule!.TripId);
            Assert.Equal(3, cached.Schedule.Revision);
            Assert.Equal(B, Assert.Single(cached.Schedule.Items));
        }
    }

    [Fact]
    public async Task Intervening_catalog_change_keeps_the_current_addition_visible()
    {
        var f = await Fixture.SeedAsync();
        var posted = new List<Action>();
        S.MainThread.Dispatch.Value = posted.Add;
        try
        {
            Assert.True(await f.Store.UpsertScheduleItemAsync(A, 2));
            Assert.True(await f.Store.ApplyDiscoverAsync(new(DateTimeOffset.UtcNow, f.Api.Bootstrap.Destination, [])));
            Assert.Single(posted)();
            await f.AssertScheduleAsync(2, A);
        }
        finally { S.MainThread.Dispatch.Value = null; }
    }

    public static IEnumerable<object[]> DeferredChanges()
    {
        foreach (var write in new[] { "replace", "rebind", "add" })
        foreach (var change in new[] { "stable", "clear", "trip", "newer", "logout", "session" })
            yield return [write, change];
    }

    [Theory]
    [MemberData(nameof(DeferredChanges))]
    public async Task Delayed_dispatch_publishes_only_the_current_schedule(string write, string change)
    {
        var f = await Fixture.SeedAsync();
        var posted = new List<Action>();
        var published = new List<S.ScheduleCacheUpdatedEventArgs>();
        f.Store.ScheduleUpdated += (_, args) => published.Add(args);
        S.MainThread.Dispatch.Value = posted.Add;
        try
        {
            if (write == "rebind")
            {
                f.Session.CurrentTripId = Guid.NewGuid();
                f.Session.ContextVersion++;
            }
            Assert.True(await (write switch
            {
                "replace" => f.Store.ReplaceScheduleAsync(f.Schedule(2, A)),
                "rebind" => f.Store.RebindTripAsync(f.Schedule(2, A)),
                _ => f.Store.UpsertScheduleItemAsync(A, 2)
            }));
            var first = Assert.Single(posted);
            Assert.Empty(f.Observed);
            switch (change)
            {
                case "clear": await f.Store.ClearUserCacheAsync(f.Session.CurrentUserId); break;
                case "trip": f.Session.CurrentTripId = Guid.NewGuid(); break;
                case "session": f.Session.ContextVersion++; break;
                case "logout":
                    f.Session.CurrentUserId = null;
                    f.Session.CurrentTripId = null;
                    f.Session.ContextVersion++;
                    break;
                case "newer":
                    Assert.True(await f.Store.ReplaceScheduleAsync(f.Schedule(3, B)));
                    Assert.Equal(2, posted.Count);
                    posted[1]();
                    break;
            }
            first();
            if (change is "stable" or "newer")
            {
                var delivered = Assert.Single(published);
                Assert.NotEqual(default, delivered.SavedAt);
                Assert.Same(Assert.Single(f.Observed), delivered.Schedule);
                Assert.Equal(f.Session.CurrentTripId, delivered.Schedule.TripId);
                Assert.Equal(change == "stable" ? 2 : 3, delivered.Schedule.Revision);
                Assert.Equal(change == "stable" ? A : B, Assert.Single(delivered.Schedule.Items));
            }
            else
            {
                Assert.Empty(f.Observed);
                Assert.Empty(published);
            }
        }
        finally { S.MainThread.Dispatch.Value = null; }
    }

    [Theory]
    [InlineData("user")]
    [InlineData("trip")]
    [InlineData("session")]
    [InlineData("expired")]
    [InlineData("mode")]
    public async Task Changing_scope_during_first_write_rejects_queued_delta_without_publication(string change)
    {
        var f = await Fixture.SeedAsync();
        Task<bool> QueueThenChange()
        {
            var queued = f.Store.UpsertScheduleItemAsync(B, 3);
            switch (change)
            {
                case "user": f.Session.CurrentUserId = Guid.NewGuid(); break;
                case "trip": f.Session.CurrentTripId = Guid.NewGuid(); break;
                case "session": f.Session.ContextVersion++; break;
                case "expired": f.Session.HasKnownValidAccess = false; break;
                case "mode": f.Session.AccessMode = SessionAccessMode.FreeMapPreview; break;
            }
            return queued;
        }
        await f.OverlapAsync(() => f.Store.UpsertScheduleItemAsync(A, 2), QueueThenChange, expected: false);
        Assert.Empty(f.Observed);
        Assert.DoesNotContain(f.Disk.Snapshots, x => x.Schedule!.Items.Any(item => item.Id == B.Id));
        if (change != "session") Assert.Null(await f.Store.GetCachedAsync());
    }

    [Fact]
    public async Task Logout_during_write_clears_old_copies_and_rejects_queued_work()
    {
        var f = await Fixture.SeedAsync();
        var user = f.Session.CurrentUserId;
        Task? clear = null;
        Task<bool> QueueThenSignOut()
        {
            var queued = f.Store.UpsertScheduleItemAsync(B, 3);
            f.Session.CurrentUserId = Guid.NewGuid();
            f.Session.ContextVersion++;
            clear = f.Store.ClearUserCacheAsync(user);
            return queued;
        }
        await f.OverlapAsync(() => f.Store.UpsertScheduleItemAsync(A, 2), QueueThenSignOut, expected: false);
        await clear!.WaitAsync(Timeout);
        Assert.Empty(f.Observed);
        Assert.Empty(f.Disk.Snapshots);
        Assert.Null(await f.Store.GetCachedAsync());
    }
}
