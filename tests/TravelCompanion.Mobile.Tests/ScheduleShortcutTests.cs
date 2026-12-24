using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Pages
{
    public sealed class ScheduleItemDetailPage;
    public sealed record TomorrowOverviewPage(TripScheduleDto Schedule, DateOnly Date, TodayHotelBaseDto? Hotel);
}

namespace TravelCompanion.Mobile.Tests
{
    [Collection("Free map session")]
    public sealed class ScheduleShortcutTests : IDisposable
    {
        private readonly AuthSessionService sessions = new();
        private readonly Guid trip = Guid.NewGuid();
        private readonly DateOnly today = new(2026, 10, 8);
        private readonly TravelerCapabilitiesDto capabilities = new(true, true, true, false, false, true);
        private readonly NetworkAccess originalNetwork = Connectivity.Current.NetworkAccess;

        private async Task<ScheduleViewModel> OpenAsync(bool readOnly = false)
        {
            Shell.Current = new();
            await sessions.SaveAsync(new(Guid.NewGuid(), "review@example.test", "Test", false, "local", trip,
                AccessMode: readOnly ? SessionAccessMode.BuilderReadOnly : SessionAccessMode.Builder,
                ExperienceMode: ExperienceMode.SelfServiceBuilder, Capabilities: capabilities));
            var bootstrap = new MobileBootstrapStore();
            var sync = new MobileSyncStateStore();
            var api = new TravelCompanionApiClient();
            var cache = new OfflineCacheService();
            var documents = new TripDocumentStore(cache, sessions, api, new ReservationDocumentLinkStore(cache, sessions));
            var offline = new OfflineTripPreparationService(sessions, bootstrap, api, cache, documents, new(), sync);
            var vm = new ScheduleViewModel(sessions, offline, bootstrap, sync);
            sessions.StateChanged += (_, _) => vm.RefreshShortcuts();
            vm.SetOverviewForTest(Schedule(), today, today);
            return vm;
        }

        private TripScheduleDto Schedule(bool withUpcoming = false)
        {
            var tomorrow = new ScheduleItemDto(Guid.NewGuid(), null, ReservationType.Event, today.AddDays(1),
                new(11, 0), null, new(12, 0), "Museum", "Tokyo", "Museum", "Address", "", "",
                null, null, null, null, null, null);
            return new(trip, "Traveler", "Japan", today, today.AddDays(3),
                withUpcoming ? [tomorrow, tomorrow with { Id = Guid.NewGuid(), Date = today }] : [tomorrow])
            { TimeZoneId = "Asia/Tokyo" };
        }

        private void Sync(MobileFeatureFlagsDto features, int minutes = 30) =>
            sessions.ApplySyncState(new(capabilities, DateTimeOffset.UtcNow.AddMinutes(minutes),
                sessions.CurrentTripId, null, null, 1, 1, 1, 1, 1, Features: features));

        [Fact]
        public async Task Flags_are_independent_and_commands_recheck_before_navigating()
        {
            var vm = await OpenAsync();
            Assert.False(vm.HasDailyOverview);
            Assert.False(vm.HasFreeTimeShortcut);
            await vm.OpenTomorrowCommand.ExecuteAsync(null);
            await vm.FreeTimeCommand.ExecuteAsync(null);
            Assert.Empty(Shell.Current.Navigation.Modals);
            Assert.Empty(Shell.Current.Navigations);
            var changes = new List<string?>();
            vm.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
            Sync(new(PlanNow: true, Assistant: true));
            Assert.Contains(nameof(vm.HasFreeTimeShortcut), changes);
            Assert.True(vm.HasFreeTimeShortcut);
            Assert.False(vm.HasTomorrowOverview);
            await vm.FreeTimeCommand.ExecuteAsync(null);
            var route = Assert.Single(Shell.Current.Navigations);
            Assert.Equal("assistant", route.Route);
            Assert.Equal(today, route.Parameters["FreeTimeDate"]);
            Sync(new(Tomorrow: true));
            Assert.Contains(nameof(vm.HasTomorrowOverview), changes);
            Assert.False(vm.HasFreeTimeShortcut);
            Assert.True(vm.HasDailyOverview);
            Assert.True(vm.HasTomorrowOverview);
            Assert.Equal("Museum", vm.TomorrowSummary);
            await vm.OpenTomorrowCommand.ExecuteAsync(null);
            var page = Assert.IsType<TomorrowOverviewPage>(Assert.Single(Shell.Current.Navigation.Modals));
            Assert.Equal(today.AddDays(1), page.Date);
            Sync(new());
            Assert.False(vm.HasDailyOverview);
            await vm.OpenTomorrowCommand.ExecuteAsync(null);
            await vm.FreeTimeCommand.ExecuteAsync(null);
            Assert.Single(Shell.Current.Navigation.Modals);
            Assert.Single(Shell.Current.Navigations);
        }

        [Fact]
        public async Task Disabling_tomorrow_preserves_the_next_activity_and_selected_day()
        {
            var vm = await OpenAsync();
            vm.SetOverviewForTest(Schedule(withUpcoming: true), today, today);
            Assert.True(vm.HasDailyOverview);
            Assert.True(vm.HasFocusItem);
            Assert.False(vm.HasTomorrowOverview);
            vm.SetOverviewForTest(Schedule(), today, today.AddDays(1));
            Sync(new(PlanNow: true, Assistant: true, Tomorrow: true));
            Assert.False(vm.HasDailyOverview);
            Assert.False(vm.HasFreeTimeShortcut);
            Assert.Equal(today.AddDays(1), vm.SelectedDateForTest);
        }

        [Fact]
        public async Task Read_only_itinerary_can_show_tomorrow_without_assistant_access()
        {
            var vm = await OpenAsync(readOnly: true);
            Sync(new(PlanNow: true, Assistant: true, Tomorrow: true));
            Assert.True(vm.HasTomorrowOverview);
            Assert.False(vm.HasFreeTimeShortcut);
            await vm.FreeTimeCommand.ExecuteAsync(null);
            Assert.Empty(Shell.Current.Navigations);
        }

        [Theory]
        [InlineData("expired")]
        [InlineData("trip")]
        [InlineData("logout")]
        public async Task Old_shortcuts_cannot_navigate_when_access_changes(string change)
        {
            var vm = await OpenAsync();
            var both = new MobileFeatureFlagsDto(PlanNow: true, Assistant: true, Tomorrow: true);
            Sync(both);
            Assert.True(vm.HasFreeTimeShortcut && vm.HasTomorrowOverview);
            if (change == "expired") Sync(both, -1);
            else if (change == "trip") { sessions.MarkTripConfigured(Guid.NewGuid()); Sync(both); }
            else sessions.Clear();
            await vm.FreeTimeCommand.ExecuteAsync(null);
            await vm.OpenTomorrowCommand.ExecuteAsync(null);
            Assert.Empty(Shell.Current.Navigations);
            Assert.Empty(Shell.Current.Navigation.Modals);
            Assert.False(vm.HasDailyOverview);
        }

        [Theory]
        [InlineData("es", "1 día para salir", "1 día")]
        [InlineData("en-US", "1 day until departure", "1 day")]
        public async Task Departure_uses_Japan_midnight_and_localized_singular_counts(string language,
            string countdown, string duration)
        {
            var resources = LocalizationResourceManager.Instance;
            var original = resources.CurrentCulture.Name;
            try
            {
                resources.SetCulture(language);
                var vm = await OpenAsync();
                var schedule = Schedule() with { EndsOn = today, Items = [] };
                vm.SetOverviewForTest(schedule, today.AddDays(-1), today);
                var midnight = new DateTimeOffset(2026, 10, 8, 0, 0, 0, TimeSpan.FromHours(9))
                    .ToOffset(TimeSpan.FromHours(-7));
                vm.RefreshDepartureCover(midnight.AddSeconds(-1));
                Assert.True(vm.ShowDepartureCover);
                var cover = Assert.IsType<DepartureSummary>(vm.Departure);
                Assert.Equal(countdown, cover.CountdownDescription);
                Assert.Equal(duration, cover.ItineraryCount);
                Assert.Equal("0", cover.BookingsCount);
                Assert.Equal("Japan", cover.Cities);
                Assert.DoesNotContain("–", cover.Dates);
                vm.RefreshDepartureCover(midnight);
                Assert.False(vm.ShowDepartureCover);
                Assert.Null(vm.Departure);
            }
            finally { resources.SetCulture(original); }
        }

        [Fact]
        public async Task Departure_counts_inclusive_days_and_same_bookings_as_the_list_even_offline()
        {
            var vm = await OpenAsync(readOnly: true);
            Connectivity.Current.NetworkAccess = NetworkAccess.None;
            var schedule = Schedule();
            var visit = Assert.Single(schedule.Items);
            var stay = visit with { Id = Guid.NewGuid(), Type = ReservationType.Lodging, Date = today, City = "Kyoto" };
            schedule = schedule with
            {
                Items = [visit, stay, stay, visit with { Id = Guid.NewGuid(), ConfirmationCode = "AI-PLAN" },
                    visit with { Id = Guid.NewGuid(), ConfirmationCode = "R-001", City = "tokyo " }]
            };
            vm.SetOverviewForTest(schedule, today.AddDays(-12), today.AddDays(1));
            vm.SetCityForTest(today.AddDays(2), "Osaka");
            vm.SetCityForTest(today.AddDays(-1), "Out of range");
            var now = new DateTimeOffset(2026, 9, 26, 1, 0, 0, TimeSpan.Zero);
            vm.RefreshDepartureCover(now);
            var cover = Assert.IsType<DepartureSummary>(vm.Departure);
            Assert.Equal("12", cover.DaysToGo);
            Assert.Equal("2", cover.BookingsCount);
            Assert.StartsWith("4 ", cover.ItineraryCount);
            Assert.Equal("Kyoto · Tokyo · Osaka", cover.Cities);
            Assert.Contains("2026", cover.Dates);
            vm.RefreshDepartureCover(now.AddSeconds(1));
            Assert.Same(cover, vm.Departure);
            vm.SetCityForTest(today.AddDays(2), "Nara");
            vm.RefreshDepartureCover(now.AddSeconds(2));
            Assert.Equal("Kyoto · Tokyo · Nara", vm.Departure?.Cities);
            vm.RefreshDepartureCover(now.AddDays(12));
            Assert.False(vm.ShowDepartureCover);
            Assert.Equal(today, vm.SelectedDateForTest);
        }

        [Theory]
        [InlineData(FreeAccessPolicy.TimedTrial, false)]
        [InlineData(FreeAccessPolicy.PersistentFree, true)]
        public async Task Departure_only_expires_the_draft_for_timed_access(FreeAccessPolicy policy, bool remains)
        {
            var vm = await OpenAsync();
            var expiration = new DateTimeOffset(2026, 10, 6, 1, 0, 0, TimeSpan.Zero);
            var trial = new TrialAccessStatusDto(true, TrialAccessState.ReadOnly, expiration.AddDays(-1),
                expiration, 0, 24.99m, "EUR", null) { FreePolicy = policy };
            sessions.ApplySyncState(new(capabilities, DateTimeOffset.UtcNow.AddDays(1), trip, null, null,
                1, 1, 1, 1, 1, TrialAccess: trial, AccessMode: SessionAccessMode.FreeMapPreview));
            vm.RefreshDepartureCover(expiration.AddSeconds(-1));
            Assert.True(vm.ShowDepartureCover);
            vm.RefreshDepartureCover(expiration);
            Assert.Equal(remains, vm.ShowDepartureCover);
        }

        [Fact]
        public async Task Departure_dismissal_before_loading_preserves_a_date_link_and_resets_with_the_trip()
        {
            var vm = await OpenAsync();
            var before = new DateTimeOffset(2026, 10, 6, 1, 0, 0, TimeSpan.Zero);
            vm.DismissDepartureCover();
            vm.SetOverviewForTest(Schedule(), today.AddDays(-2), today.AddDays(1));
            vm.RefreshDepartureCover(before);
            Assert.False(vm.ShowDepartureCover);
            vm.RefreshDepartureCover(before.AddDays(2));
            Assert.Equal(today.AddDays(1), vm.SelectedDateForTest);
            vm.ResetDepartureCover();
            vm.RefreshDepartureCover(before);
            Assert.True(vm.ShowDepartureCover);
            vm.DismissDepartureCover();
            vm.RefreshDepartureCover(before);
            Assert.False(vm.ShowDepartureCover);
        }

        [Theory]
        [InlineData("expired")]
        [InlineData("trip")]
        [InlineData("account")]
        [InlineData("logout")]
        public async Task Departure_on_return_discards_the_previous_cover_and_does_not_change_selection(string change)
        {
            var vm = await OpenAsync();
            var before = new DateTimeOffset(2026, 10, 6, 1, 0, 0, TimeSpan.Zero);
            vm.SetOverviewForTest(Schedule(), today.AddDays(-2), today.AddDays(1));
            vm.RefreshDepartureCover(before);
            Assert.True(vm.ShowDepartureCover);
            switch (change)
            {
                case "expired": Sync(new(), -1); break;
                case "trip": sessions.MarkTripConfigured(Guid.NewGuid()); break;
                case "account": await sessions.SaveAsync(new(Guid.NewGuid(), "other@example.test", "Other", false, "local", trip)); break;
                case "logout": sessions.Clear(); break;
            }
            vm.RefreshDepartureCover(before);
            Assert.False(vm.ShowDepartureCover);
            Assert.Null(vm.Departure);
            vm.RefreshDepartureCover(before.AddDays(2));
            Assert.Equal(today.AddDays(1), vm.SelectedDateForTest);
        }

        [Theory]
        [InlineData("trip")]
        [InlineData("session")]
        [InlineData("shortened")]
        public async Task Pass_return_does_not_apply_to_a_different_trip_session_or_date_range(string change)
        {
            var vm = await OpenAsync();
            var context = sessions.ContextVersion;
            Assert.True(vm.RememberPassDay(context, today.AddDays(3)));
            var schedule = Schedule();
            if (change == "trip") schedule = schedule with { TripId = Guid.NewGuid() };
            if (change == "shortened") schedule = schedule with { EndsOn = today.AddDays(1) };
            if (change == "session") sessions.Clear();
            Assert.Null(vm.TakePassDay(schedule));
            Assert.False(vm.HasPendingPassDay);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Invalidating_today_retries_the_selected_day_once_without_reporting_a_connection_failure(bool twice)
        {
            var vm = await OpenAsync();
            var day = today.AddDays(3);
            await vm.SelectInitialDateAsync(day);
            var notices = new List<string?>();
            vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.StatusMessage)) notices.Add(vm.StatusMessage); };
            var reads = 0;
            vm.DayStore.Refresh = async date =>
            {
                Assert.Equal(day, date);
                if (++reads == 1 || twice)
                {
                    await vm.DayStore.InvalidateAllAsync();
                    throw new OperationCanceledException(new CancellationToken(true));
                }
                return ApiCallResult<TodayDto>.Success(new(DateTimeOffset.UtcNow, day, null, []));
            };
            await vm.LoadSelectedDayAsync();
            Assert.Equal(2, reads);
            Assert.Equal(day, vm.SelectedDateForTest);
            Assert.Equal(twice ? null : day, vm.AppliedToday?.Date);
            Assert.Empty(notices);
            Assert.False(vm.HasError);
        }

        [Theory]
        [InlineData("timeout")]
        [InlineData("network")]
        [InlineData("unavailable")]
        [InlineData("after-invalidation")]
        public async Task Genuine_failure_is_visible_until_the_current_day_recovers_or_a_different_day_loads(string failure)
        {
            var vm = await OpenAsync();
            var reads = 0;
            vm.DayStore.Refresh = async _ =>
            {
                if (++reads == 1 && failure == "after-invalidation")
                {
                    await vm.DayStore.InvalidateAllAsync();
                    throw new OperationCanceledException();
                }
                return failure switch
                {
                    "timeout" => throw new TaskCanceledException(),
                    "network" => throw new HttpRequestException(),
                    _ => ApiCallResult<TodayDto>.TransientFailure()
                };
            };
            await vm.LoadSelectedDayAsync();
            Assert.Equal(failure == "after-invalidation" ? 2 : 1, reads);
            Assert.Equal(LocalizationResourceManager.Instance["AssistantOfflineStatusNoCache"], vm.StatusMessage);
            if (failure == "network") await vm.SelectInitialDateAsync(today.AddDays(3));
            vm.DayStore.Refresh = date => Task.FromResult(ApiCallResult<TodayDto>.Success(new(DateTimeOffset.UtcNow, date, null, [])));
            await vm.LoadSelectedDayAsync();
            Assert.False(vm.HasStatus);
            Assert.Equal(vm.SelectedDateForTest, vm.AppliedToday?.Date);
        }

        [Fact]
        public async Task Fresh_cache_clears_the_previous_connection_notice_but_not_unrelated_feedback()
        {
            var vm = await OpenAsync();
            vm.DayStore.CachedDay = new(DateTimeOffset.UtcNow, today, null, []);
            vm.DayStore.Refresh = _ => Task.FromResult(ApiCallResult<TodayDto>.TransientFailure());
            await vm.LoadSelectedDayAsync();
            Assert.Same(vm.DayStore.CachedDay, vm.AppliedToday);
            Assert.True(vm.HasStatus);
            vm.DayStore.Fresh = true;
            await vm.LoadSelectedDayAsync();
            Assert.False(vm.HasStatus);
            vm.StatusMessage = "Visit saved";
            await vm.LoadSelectedDayAsync();
            Assert.Equal("Visit saved", vm.StatusMessage);
        }

        [Theory]
        [InlineData("cancel")]
        [InlineData("session")]
        [InlineData("date")]
        public async Task Leaving_the_current_day_does_not_retry_the_old_request_or_show_an_error(string change)
        {
            var vm = await OpenAsync();
            using var cancel = new CancellationTokenSource();
            var reads = 0;
            vm.DayStore.Refresh = async _ =>
            {
                reads++;
                if (change == "cancel") cancel.Cancel();
                if (change == "session") sessions.Clear();
                if (change == "date") await vm.SelectInitialDateAsync(today.AddDays(1));
                await vm.DayStore.InvalidateAllAsync();
                throw new OperationCanceledException();
            };
            await vm.LoadSelectedDayAsync(cancel.Token);
            Assert.Equal(1, reads);
            Assert.False(vm.HasStatus);
            Assert.Null(vm.AppliedToday);
        }

        public void Dispose()
        {
            sessions.Clear();
            Shell.Current = new();
            Connectivity.Current.NetworkAccess = originalNetwork;
        }
    }
}
