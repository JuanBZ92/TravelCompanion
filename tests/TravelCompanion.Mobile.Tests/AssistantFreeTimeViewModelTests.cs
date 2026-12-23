using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class AssistantFreeTimeViewModelTests
{
    private static readonly DateOnly Day = new(2026, 10, 8);
    private static readonly DateTimeOffset Now = new(2026, 10, 8, 1, 0, 0, TimeSpan.Zero);
    private static AuthSessionDto Session() => new(Guid.NewGuid(), "review@example.test", "Traveler", false,
        "token", Guid.NewGuid());
    internal static void SetPlanNow(AuthSessionService sessions, bool enabled) =>
        sessions.ApplySyncState(new(new(true, true, true, false, false, true), DateTimeOffset.UtcNow.AddHours(1),
            sessions.CurrentTripId, null, null, 1, 1, 1, 1, 1, Features: new(PlanNow: enabled)));
    private static OfflineCacheResult<MobileBootstrapDto> Snapshot(AuthSessionDto session) => new(new(
        DateTimeOffset.UtcNow, new(Guid.NewGuid(), "Japan", "japan", "JP", "", ""),
        new(session.UserId, session.Email, session.DisplayName, [], [], [], []), [], [],
        new(session.TripId!.Value, "Traveler", "Japan", Day, Day.AddDays(5), []) { TimeZoneId = "Asia/Tokyo" }),
        DateTimeOffset.UtcNow);

    [Fact]
    public async Task Disabled_shortcut_and_date_route_do_not_start_search_or_read_a_cached_trip()
    {
        var sessions = new AuthSessionService();
        try
        {
            var session = Session();
            await sessions.SaveAsync(session);
            var bootstrap = new MobileBootstrapStore { ReadCached = _ => throw new InvalidOperationException() };
            var vm = new TravelChatViewModel(sessions, bootstrap) { FreeTimeClock = () => Now };
            Assert.False(vm.CanUseFreeTime);
            await vm.OpenFreeTimeCommand.ExecuteAsync(null);
            await vm.OpenFreeTimeForDateAsync(Day);
            Assert.True(vm.ShowAssistantHome);
            Assert.True(vm.IsStandardQuickSearch);
            Assert.True(vm.CanSubmitQuickSearch);
            Assert.Equal(0, vm.SearchOpened);
            Assert.Null(vm.ErrorMessage);

            var changes = new List<string?>();
            vm.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
            SetPlanNow(sessions, true);
            vm.RefreshFreeTimeAccess();
            Assert.Contains(nameof(vm.CanUseFreeTime), changes);
            Assert.True(vm.CanUseFreeTime);
            SetPlanNow(sessions, false);
            await vm.OpenFreeTimeForDateAsync(Day);
            Assert.False(vm.CanUseFreeTime);
            Assert.Equal(0, vm.SearchOpened);
        }
        finally { sessions.Clear(); }
    }

    [Fact]
    public async Task Read_only_access_blocks_the_date_route_even_with_the_extra_enabled()
    {
        var sessions = new AuthSessionService();
        try
        {
            var session = Session() with { AccessMode = SessionAccessMode.BuilderReadOnly };
            await sessions.SaveAsync(session);
            SetPlanNow(sessions, true);
            var vm = new TravelChatViewModel(sessions, new() { Value = Snapshot(session).Value })
            { FreeTimeClock = () => Now };
            Assert.True(sessions.Features.PlanNow);
            await vm.OpenFreeTimeForDateAsync(Day);
            Assert.False(vm.CanUseFreeTime);
            Assert.False(vm.IsFreeTimeSearch);
            Assert.True(vm.ShowAssistantHome);
        }
        finally { sessions.Clear(); }
    }

    [Theory]
    [InlineData("feature")]
    [InlineData("date")]
    [InlineData("account")]
    [InlineData("trip")]
    [InlineData("surface")]
    public async Task Delayed_cache_cannot_open_free_time_after_the_original_selection_changes(string change)
    {
        var sessions = new AuthSessionService();
        try
        {
            var session = Session(); await sessions.SaveAsync(session);
            SetPlanNow(sessions, true);
            var delayed = new TaskCompletionSource<OfflineCacheResult<MobileBootstrapDto>?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var bootstrap = new MobileBootstrapStore { ReadCached = _ => delayed.Task };
            var vm = new TravelChatViewModel(sessions, bootstrap) { PlanningDate = Day.ToDateTime(TimeOnly.MinValue), FreeTimeClock = () => Now };
            var setup = vm.OpenFreeTimeForDateAsync(null);
            if (change == "feature") SetPlanNow(sessions, false);
            else if (change == "date") vm.PlanningDate = Day.AddDays(1).ToDateTime(TimeOnly.MinValue);
            else if (change == "surface") vm.ChangeSurface();
            else await sessions.SaveAsync(change == "trip" ? session with { TripId = Guid.NewGuid() } : Session());
            delayed.SetResult(Snapshot(session)); await setup;
            Assert.Equal(0, vm.SearchOpened);
            Assert.False(vm.IsFreeTimeSearch);
            Assert.Null(vm.ErrorMessage);
        }
        finally { sessions.Clear(); }
    }

    [Theory]
    [InlineData("feature")]
    [InlineData("date")]
    [InlineData("request")]
    [InlineData("surface")]
    public async Task Delayed_city_resolution_does_not_replace_a_new_day_surface_or_a_request_already_in_progress(string change)
    {
        var sessions = new AuthSessionService();
        try
        {
            var session = Session(); await sessions.SaveAsync(session);
            SetPlanNow(sessions, true);
            var delayed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var bootstrap = new MobileBootstrapStore { Value = Snapshot(session).Value };
            var vm = new TravelChatViewModel(sessions, bootstrap)
            { PlanningDate = Day.ToDateTime(TimeOnly.MinValue), FreeTimeClock = () => Now, ResolveCity = _ => delayed.Task };
            var setup = vm.OpenFreeTimeForDateAsync(null);
            if (change == "feature") SetPlanNow(sessions, false);
            else if (change == "request") vm.IsBusy = true;
            else if (change == "surface") vm.ChangeSurface();
            else vm.PlanningDate = Day.AddDays(1).ToDateTime(TimeOnly.MinValue);
            delayed.SetResult(); await setup;
            Assert.Equal(0, vm.SearchOpened);
            Assert.False(vm.IsFreeTimeSearch);
            Assert.Equal(change == "request", vm.IsBusy);
            Assert.Null(vm.ErrorMessage);
        }
        finally { sessions.Clear(); }
    }

    [Fact]
    public async Task Express_starts_with_interest_for_today_in_trip_zone_even_when_route_requests_another_date()
    {
        var sessions = new AuthSessionService();
        try
        {
            var session = Session(); await sessions.SaveAsync(session);
            SetPlanNow(sessions, true);
            var bootstrap = new MobileBootstrapStore { Value = Snapshot(session).Value };
            var vm = new TravelChatViewModel(sessions, bootstrap) { PlanningDate = Day.ToDateTime(TimeOnly.MinValue), FreeTimeClock = () => Now };
            await vm.OpenFreeTimeForDateAsync(Day.AddDays(1));
            Assert.Equal(1, vm.SearchOpened);
            Assert.True(vm.IsFreeTimeSearch);
            Assert.True(vm.DateSelectedByTraveler);
            Assert.Equal(Day, DateOnly.FromDateTime(vm.PlanningDate));
            Assert.True(vm.ShowFreeTimeInterests);
            Assert.False(vm.ShowFreeTimeArea);
            Assert.Equal(0, vm.Location.Requests);
            Assert.Equal(4, vm.FreeTimeDurations.Count);
            Assert.False(vm.CanSubmitQuickSearch);
            Assert.Null(vm.PendingRetryRequest);
        }
        finally { sessions.Clear(); }
    }

    [Fact]
    public async Task Double_tap_during_cache_read_opens_free_time_only_once()
    {
        var sessions = new AuthSessionService();
        try
        {
            var session = Session(); await sessions.SaveAsync(session);
            SetPlanNow(sessions, true);
            var delayed = new TaskCompletionSource<OfflineCacheResult<MobileBootstrapDto>?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var reads = 0;
            var bootstrap = new MobileBootstrapStore { ReadCached = _ => { reads++; return delayed.Task; } };
            var vm = new TravelChatViewModel(sessions, bootstrap) { PlanningDate = Day.ToDateTime(TimeOnly.MinValue), FreeTimeClock = () => Now };
            var first = vm.OpenFreeTimeForDateAsync(null);
            await vm.OpenFreeTimeForDateAsync(null);
            Assert.Equal(1, reads);
            delayed.SetResult(Snapshot(session)); await first;
            Assert.Equal(1, vm.SearchOpened);
        }
        finally { sessions.Clear(); }
    }
}
