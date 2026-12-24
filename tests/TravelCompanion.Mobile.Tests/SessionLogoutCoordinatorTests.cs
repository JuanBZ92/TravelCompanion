extern alias Logout;

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using L = Logout::TravelCompanion.Mobile.Services;
using Resettable = Logout::TravelCompanion.Mobile.ViewModels.ISessionStateResettable;
using Secure = Logout::SecureStorage;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class SessionLogoutCoordinatorTests
{
    // Both one-second revocation budgets fit, but the blocked provider stays suspended.
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(4);
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task Confirming_a_pass_preserves_setup_but_drops_trial_permissions_and_logout_clears_the_setup()
    {
        using var f = new Fixture();
        var start = new DateOnly(2027, 5, 6);
        var end = start.AddDays(2);
        var trial = new TrialAccessStatusDto(true, TrialAccessState.ReadOnly, null, null, 0, 0, "EUR", null);
        await f.Session.SaveAsync(f.A with { AccessMode = SessionAccessMode.FreeMapPreview, TrialAccess = trial });
        var trips = new L.BuilderTripStore(f.Api, f.Session, f.Disk, f.State, NullLogger<L.BuilderTripStore>.Instance);
        var setup = new BuilderTripSetupDto(true, f.A.TripId, 5, start, end, "Japan", "Asia/Tokyo",
            [new("Kyoto", start, end, "Guest hotel")], TrialAccess: trial);
        await trips.SaveAsync(setup);

        var paid = f.A with { AccessMode = SessionAccessMode.Builder, ExperienceMode = ExperienceMode.SelfServiceBuilder,
            TrialAccess = trial with { IsTrial = false, State = TrialAccessState.Paid }, Token = "paid-token" };
        await f.Session.SaveAsync(paid);
        await f.Logout.ResetContentAsync(paid.UserId, expectedContextVersion: f.Session.ContextVersion,
            retainBuilderTrip: paid.TripId);
        var stored = await trips.GetAsync(paid.Token);
        Assert.NotNull(stored);
        Assert.Equal(paid.TripId, stored.TripId);
        Assert.Equal(start, stored.ArrivalDate);
        Assert.Equal(end, stored.DepartureDate);
        Assert.Equal("Guest hotel", Assert.Single(stored.Segments).HotelName);
        Assert.Null(stored.TrialAccess);
        var key = $"builder-trip-v1-{System.Globalization.CultureInfo.CurrentUICulture.Name}-trip-{paid.TripId}-{paid.UserId}";
        Assert.NotNull(await f.Disk.GetAsync<BuilderTripSetupDto>(key));
        await f.Logout.LogoutAsync();
        Assert.Null(await f.Disk.GetAsync<BuilderTripSetupDto>(key));
    }

    [Fact]
    public async Task Queued_account_reset_cannot_clear_the_next_sessions_pending_action_or_reset_its_view()
    {
        using var release = new ManualResetEventSlim();
        var entered = Signal();
        var resets = 0;
        var timedOut = false;
        using var f = new Fixture(new ResetObserver(() =>
        {
            if (Interlocked.Increment(ref resets) != 1) return;
            // The final synchronous callback still owns the logout lock.
            entered.SetResult();
            timedOut = !release.Wait(Limit);
        }));
        await f.Session.SaveAsync(f.A);
        var version = f.Session.ContextVersion;
        var first = Task.Run(() => f.Logout.ResetContentAsync(f.A.UserId));
        Task queued;
        try
        {
            await entered.Task.WaitAsync(Limit);
            queued = f.Logout.ResetContentAsync(f.A.UserId, expectedContextVersion: version);
            Assert.False(queued.IsCompleted);
            await f.Session.SaveAsync(f.B);
            f.Pending.SetAdaptation(new(2026, 1, 1), null, "B", null);
        }
        finally { release.Set(); }
        await Task.WhenAll(first, queued).WaitAsync(Limit);
        Assert.False(timedOut);
        Assert.Equal(1, resets);
        Assert.Equal("B", f.Pending.Adaptation?.Reason);
        Assert.Equal(f.B.Token, await f.Session.GetTokenAsync());
    }

    private sealed class ResetObserver(Action reset) : Resettable
    {
        public void ResetForNewSession() => reset();
    }

    [Fact]
    public async Task Permission_revoked_after_scheduling_cancels_the_previous_snapshot()
    {
        using var f = new Fixture();
        await f.Session.SaveAsync(f.A);
        f.Reminders.Start();
        await f.Api.NotifyItineraryChangedAsync();
        Assert.Equal("A", f.Replacements.Last());
        f.PermissionGranted = false;
        await f.Api.NotifyItineraryChangedAsync();
        Assert.Equal("", f.Replacements.Last());
        f.PermissionGranted = true;
        await f.Api.NotifyItineraryChangedAsync();
        Assert.Equal("A", f.Replacements.Last());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Earlier_permission_result_is_discarded_even_when_account_and_trip_still_match(bool activateAgain)
    {
        using var f = new Fixture();
        await f.Session.SaveAsync(f.A);
        f.Reminders.Start();
        f.BeforePermission = f.PauseFirstAsync;
        var refresh = f.Api.NotifyItineraryChangedAsync();
        await f.Entered.Task.WaitAsync(Limit);
        if (activateAgain)
        {
            f.Reminders.Refresh();
            Assert.Equal("A", f.Replacements.Last());
        }
        else
        {
            f.Session.MarkTripConfigured(Guid.NewGuid());
            f.Session.MarkTripConfigured(f.A.TripId!.Value);
        }
        var calls = f.Replacements.Count;
        f.Release.TrySetResult();
        await refresh.WaitAsync(Limit);
        Assert.Equal(calls, f.Replacements.Count);
    }

    [Theory]
    [InlineData("credential")]
    [InlineData("network")]
    [InlineData("permission")]
    public async Task Logout_and_next_login_finish_while_an_old_reminder_refresh_is_suspended(string stage)
    {
        using var f = new Fixture();
        await f.Session.SaveAsync(f.A);
        f.Reminders.Start();
        switch (stage)
        {
            case "credential": Secure.Default.BeforeGet = _ => f.PauseFirstAsync(); break;
            case "network": f.BeforeReminders = f.PauseFirstAsync; break;
            case "permission": f.BeforePermission = f.PauseFirstAsync; break;
        }

        // The itinerary event awaits the same refresh used by window activation.
        var refresh = f.Api.NotifyItineraryChangedAsync();
        await f.Entered.Task.WaitAsync(Limit);
        await f.LogoutAndLoginAsync();
        var calls = f.Replacements.Count;
        Assert.Equal("B", f.Replacements.Last());
        f.Release.TrySetResult();
        await refresh.WaitAsync(Limit);
        Assert.Equal(calls, f.Replacements.Count);
        Assert.DoesNotContain("A", f.Replacements);
        if (stage == "credential") Assert.DoesNotContain(f.A.Token, f.ReminderRequests);
        Assert.Equal(f.B.Token, await f.Session.GetTokenAsync());
    }

    [Theory]
    [InlineData("storage", 0)]
    [InlineData("offline", 1)]
    [InlineData("available", 1)]
    public async Task Local_logout_survives_restart_even_without_remote_acknowledgement(string stage, int attempts)
    {
        using var f = new Fixture();
        await f.Session.SaveAsync(f.A);
        await f.Queue.EnqueueSaveItineraryItemAsync(new(Guid.NewGuid(), new(2026, 1, 1), new(9, 0), null));
        var counts = new List<int>();
        f.Sync.PendingCountChanged += (_, count) => counts.Add(count);
        await f.Sync.PublishPendingCountAsync();
        Assert.Equal(1, Assert.Single(counts));
        var reads = 0;
        Secure.Default.BeforeRead = _ =>
        {
            Interlocked.Increment(ref reads);
            return stage == "storage" ? f.PauseFirstAsync() : Task.CompletedTask;
        };
        f.Offline = stage == "offline";
        await f.Logout.LogoutAsync().WaitAsync(Limit);
        Assert.False(new L.AuthSessionService().HasSession);
        Assert.Null(await new L.AuthSessionService().GetTokenAsync());
        Assert.Equal(attempts, f.Revocations.Count);
        Assert.Equal(stage == "available", f.Acknowledged);
        Assert.Equal(1, reads); // No decryption of pending work once signed out.
        Assert.Equal(0, counts.Last());
        f.Release.TrySetResult();
        Secure.Default.BeforeRead = null;
        await f.Session.SaveAsync(f.A);
        Assert.Equal(1, await f.Queue.GetPendingCountAsync());
    }

    [Theory]
    [InlineData("network")]
    [InlineData("read")]
    [InlineData("metadata")]
    [InlineData("save")]
    [InlineData("save-with-bootstrap")]
    public async Task A_suspended_map_request_cannot_block_logout_or_overwrite_the_next_map(string stage)
    {
        using var f = new Fixture();
        await f.Session.SaveAsync(f.A);
        if (stage == "metadata")
        {
            f.Api.State = new(new(false, true, true, false, false), DateTimeOffset.UtcNow.AddDays(1),
                f.A.TripId, Guid.NewGuid(), "city", 1, 1, 1, 1, 1);
            Assert.NotNull(await f.State.CheckAsync(force: true));
        }
        if (stage == "read")
        {
            Assert.NotNull(await f.Map.RefreshCitiesAsync(f.A.Token));
            f.Map = new(f.Api, f.Disk, f.State, f.Session);
            f.RebuildLogout();
        }
        if (stage == "network") f.BeforeCities = f.PauseFirstAsync;
        else Secure.Default.BeforeGet = _ => f.PauseFirstAsync();
        Task<IReadOnlyList<FreeMapCityDto>?> request = stage == "read" ? ReadMapAsync() : f.Map.RefreshCitiesAsync(f.A.Token);
        async Task<IReadOnlyList<FreeMapCityDto>?> ReadMapAsync() => (await f.Map.GetCachedCitiesAsync())?.Value;
        await f.Entered.Task.WaitAsync(Limit);
        Task<MobileBootstrapDto?>? bootstrap = null;
        if (stage == "save-with-bootstrap")
        {
            // This write owns the bootstrap gate while waiting for the map's key lock.
            f.Api.Bootstrap = new(DateTimeOffset.UtcNow, new(Guid.NewGuid(), "City", "city", "XX", "", ""),
                new(f.A.UserId, f.A.Email, "A", [], [], [], []), [], [], null);
            bootstrap = f.Bootstrap.RefreshAsync(f.A.Token);
            Assert.False(bootstrap.IsCompleted);
        }
        await f.LogoutAndLoginAsync();
        if (bootstrap is not null)
        {
            // Invalidation can cancel an active write or reject the obsolete result after the key is released.
            try { Assert.Null(await bootstrap.WaitAsync(Limit)); }
            catch (OperationCanceledException) when (bootstrap.IsCanceled) { }
        }
        Assert.Equal("B", Assert.Single((await f.Map.RefreshCitiesAsync(f.B.Token).WaitAsync(Limit))!).Name);
        f.Release.TrySetResult();
        Assert.Null(await request.WaitAsync(Limit));
        var restarted = new L.FreeMapStore(f.Api, f.Disk, f.State, f.Session);
        Assert.Equal("B", Assert.Single((await restarted.GetCachedCitiesAsync())!.Value).Name);
        Assert.Single(Directory.EnumerateFiles(L.FileSystem.AppDataDirectory, "free-map-*.json", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(L.FileSystem.AppDataDirectory, "mobile-bootstrap-*.json", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_pending_first_key_write_does_not_hold_logout_or_allow_a_second_key_to_race_it()
    {
        using var f = new Fixture();
        await f.Session.SaveAsync(f.A);
        const string key = "offline_cache_encryption_key_v1";
        Secure.Default.Remove(key);
        var writes = 0;
        Secure.Default.BeforeSet = (name, _) =>
        {
            if (name != key) return Task.CompletedTask;
            Interlocked.Increment(ref writes);
            return f.PauseFirstAsync();
        };
        var outgoing = f.Map.RefreshCitiesAsync(f.A.Token);
        await f.Entered.Task.WaitAsync(Limit);
        await f.LogoutAndLoginAsync();
        Assert.Null(await outgoing.WaitAsync(Limit));
        var incoming = f.Map.RefreshCitiesAsync(f.B.Token);
        Assert.False(incoming.IsCompleted);
        f.Release.TrySetResult();
        Assert.Equal("B", Assert.Single((await incoming.WaitAsync(Limit))!).Name);
        Assert.Equal(1, writes);
        var restarted = new L.FreeMapStore(f.Api, f.Disk, f.State, f.Session);
        Assert.Equal("B", Assert.Single((await restarted.GetCachedCitiesAsync())!.Value).Name);
        Assert.Single(Directory.EnumerateFiles(L.FileSystem.AppDataDirectory, "free-map-*.json", SearchOption.AllDirectories));
    }

    private sealed class Fixture : L.ILocalReservationNotifications, IDisposable
    {
        private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("logout-tests-");
        private readonly ServiceProvider services;
        private readonly L.MobileDiscoverStore discover = new();
        private readonly L.MobileTodayStore today = new();
        public L.PendingItineraryActionStore Pending { get; } = new();
        public L.AuthSessionService Session { get; } = new();
        public L.OfflineCacheService Disk { get; } = new();
        public L.TravelCompanionApiClient Api { get; }
        public L.MobileSyncStateStore State { get; }
        public L.MobileBootstrapStore Bootstrap { get; }
        public L.FreeMapStore Map { get; set; }
        public L.ReservationReminderService Reminders { get; }
        public L.SessionLogoutService Logout { get; private set; } = null!;
        public L.OfflineSyncCoordinator Sync { get; private set; } = null!;
        public L.OfflineMutationQueueService Queue { get; }
        public AuthSessionDto A { get; } = new(Guid.NewGuid(), "a@example.invalid", "A", false, "synthetic-a", Guid.NewGuid());
        public AuthSessionDto B { get; } = new(Guid.NewGuid(), "b@example.invalid", "B", false, "synthetic-b", Guid.NewGuid());
        public TaskCompletionSource Entered { get; } = Signal();
        public TaskCompletionSource Release { get; } = Signal();
        public Func<Task>? BeforeReminders, BeforePermission, BeforeCities;
        public ConcurrentQueue<string> Replacements { get; } = new();
        public ConcurrentQueue<string> ReminderRequests { get; } = new();
        public ConcurrentQueue<string> Revocations { get; } = new();
        public bool Offline, Acknowledged;
        public Task PauseFirstAsync() => Entered.TrySetResult() ? Release.Task : Task.CompletedTask;

        public Fixture(Resettable? observer = null)
        {
            L.FileSystem.AppDataDirectory = root.FullName;
            Api = new()
            {
                LogoutAsync = (token, _) =>
                {
                    Revocations.Enqueue(token);
                    if (Offline) throw new HttpRequestException();
                    Acknowledged = true;
                    return Task.CompletedTask;
                },
                GetReservationRemindersAsync = async (token, _) =>
                {
                    ReminderRequests.Enqueue(token);
                    if (BeforeReminders is not null) await BeforeReminders();
                    return [new(token == A.Token ? "A" : "B", null, DateTimeOffset.UtcNow.AddDays(1), "", "")];
                },
                GetFreeMapCitiesAsync = async (token, _) =>
                {
                    if (BeforeCities is not null) await BeforeCities();
                    return [new("city", token == A.Token ? "A" : "B", 0, 0, 1, 1)];
                }
            };
            State = new(Api, Session, Disk, NullLogger<L.MobileSyncStateStore>.Instance);
            Bootstrap = new(Api, Session, Disk, State, NullLogger<L.MobileBootstrapStore>.Instance);
            Queue = new(Disk, Api, Bootstrap, today, State, Session, NullLogger<L.OfflineMutationQueueService>.Instance);
            Map = new(Api, Disk, State, Session);
            Reminders = new(Session, Api, Bootstrap, this, NullLogger<L.ReservationReminderService>.Instance);
            var registrations = new ServiceCollection().AddSingleton(Reminders);
            if (observer is not null) registrations.AddSingleton(observer);
            services = registrations.BuildServiceProvider();
            RebuildLogout();
        }

        public void RebuildLogout()
        {
            Sync = new(Queue, Session, Api, State, Bootstrap, discover, today, Map, new(), new(), new(),
                NullLogger<L.OfflineSyncCoordinator>.Instance);
            Logout = new(Session, Api, Bootstrap, discover, today, State,
                new(Api, Session, Disk, State, NullLogger<L.BuilderTripStore>.Instance), Map, Disk, Sync, Pending, services);
        }

        public async Task LogoutAndLoginAsync()
        {
            var leaving = Signal();
            var first = Logout.LogoutAsync(() => leaving.Task);
            var second = Logout.LogoutAsync();
            Assert.False(Session.HasSession);
            Assert.False(new L.AuthSessionService().HasSession);
            var login = Session.SaveAsync(B);
            Assert.False(login.IsCompleted);
            leaving.TrySetResult();
            await Task.WhenAll(first, second, login).WaitAsync(Limit);
            Assert.Equal(A.Token, Assert.Single(Revocations));
            Assert.True(Acknowledged);
            Assert.Equal(B.UserId, Session.CurrentUserId);
            Assert.False(Release.Task.IsCompleted);
        }

        public bool PermissionGranted { get; set; } = true;
        public async Task<bool> RequestPermissionAsync()
        {
            if (BeforePermission is not null) await BeforePermission();
            return PermissionGranted;
        }
        public Task ReplaceAsync(IReadOnlyList<ReservationReminderDto> reminders)
        {
            Replacements.Enqueue(reminders.Count == 0 ? "" : reminders.Single().Id);
            return Task.CompletedTask;
        }
        public Task ShowTestAsync(string title, string body) => Task.CompletedTask;
        public void Dispose()
        {
            Release.TrySetResult();
            Secure.Default.BeforeGet = Secure.Default.BeforeRead = null;
            Secure.Default.BeforeSet = null;
            Session.Clear();
            services.Dispose();
            root.Delete(recursive: true);
        }
    }
}
