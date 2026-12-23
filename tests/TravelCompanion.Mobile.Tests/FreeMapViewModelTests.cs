using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class FreeMapViewModelTests
{
    [Fact]
    public async Task Index_defers_markers_until_the_visitor_chooses_a_city()
    {
        using var fixture = await Fixture.CreateAsync(warm: false);
        var calls = 0;
        fixture.Api.FetchCity = () => { calls++; return Task.FromResult<FreeMapPreviewDto?>(Preview); };
        var vm = fixture.ViewModel;
        await vm.LoadCityIndexAsync(false);
        Assert.Null(vm.ErrorMessage);
        Assert.Null(vm.Preview);
        Assert.Equal(0, calls);
        vm.ExploreCity(Assert.Single(vm.Cities));
        Assert.Same(Preview, vm.Preview);
        vm.ExploreCity(City);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(false, 384, 681, 149, false, false)]
    [InlineData(false, 384, 681, 0, true, false)]
    [InlineData(true, 0, 681, 149, false, false)]
    [InlineData(true, 384, -1, 149, false, false)]
    [InlineData(true, 384, 681, 0, false, false)]
    [InlineData(true, 384, 681, 149, false, true)]
    [InlineData(true, 384, 681, 0, true, true)]
    public void Camera_waits_for_layout_and_only_requires_header_for_city_summary(
        bool ready, double width, double height, double headerHeight, bool selected, bool expected)
    {
        Assert.Equal(expected, Platforms.Android.FreeMapViewport.CanRender(ready, width, height, headerHeight, selected));
    }

    [Theory]
    [InlineData(149, 3.98)] // Tokyo, system text
    [InlineData(180, 3.98)] // Tokyo, 150%
    [InlineData(149, 4.06)] // Osaka, system text
    [InlineData(180, 4.06)] // Osaka, 150%
    public void City_overview_keeps_the_northern_pin_below_the_header(double headerBottom, double northKm)
    {
        const double width = 384, height = 681;
        var radius = Platforms.Android.FreeMapViewport.FitHeader(4.7, northKm, width, height, headerBottom);

        var pinTop = height / 2 - northKm * width / (2 * radius) - 48;
        Assert.InRange(pinTop - headerBottom, 7.99, 8.01);
    }

    [Theory]
    [InlineData(0, 384, 681, 180)] // No markers north of the center
    [InlineData(0.5, 384, 681, 180)] // Nearby markers already fit
    [InlineData(4, 384, 950, 149)] // Tall viewport
    [InlineData(4, 681, 384, 180)] // Insufficient room
    [InlineData(4, 384, 472, 180)] // Exactly zero room
    [InlineData(4, 384, 474, 180)] // One dp left would collapse the clusters
    public void City_overview_preserves_the_existing_radius_when_no_adjustment_is_needed_or_possible(
        double northKm, double width, double height, double headerBottom)
    {
        Assert.Equal(4.7, Platforms.Android.FreeMapViewport.FitHeader(4.7, northKm, width, height, headerBottom));
    }

    [Theory]
    [InlineData("es", "Ampliar mapa", "Reducir mapa")]
    [InlineData("en-US", "Zoom in", "Zoom out")]
    public void Map_zoom_actions_have_distinct_localized_names(string culture, string zoomIn, string zoomOut)
    {
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(culture);
            Assert.Equal(zoomIn, resources["MapZoomIn"]);
            Assert.Equal(zoomOut, resources["MapZoomOut"]);
        }
        finally { resources.SetCulture(previous); }
    }

    private static readonly FreeMapCityDto City = new("tokyo", "Tokyo", 35, 139, 3, 0);
    private static readonly FreeMapPreviewDto Preview = new(DateTimeOffset.UtcNow, City, null, 0, 0, []);

    [Theory]
    [InlineData("es", "1 gratis", "1 con pase")]
    [InlineData("en-US", "1 free", "1 with a pass")]
    public async Task Free_markers_stay_above_pass_markers_and_selection_keeps_the_access_symbol(
        string culture, string freeCount, string passCount)
    {
        using var fixture = await Fixture.CreateAsync(warm: false);
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(culture);
            var place = new RecommendationDto(Guid.NewGuid(), Guid.NewGuid(), "Café", "Food", "Tokyo",
                "Coffee", [], "low", 35, 139, 20, null, null, Shared.ContentAccessLevel.Free, [], null);
            var free = new FreeMapMarkerDto("free", 35, 139, FreeMapMarkerAccess.Unlocked, place);
            var locked = new FreeMapMarkerDto("pass", 35, 139, FreeMapMarkerAccess.Locked, null);
            fixture.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(
                Preview with { UnlockedCount = 1, LockedCount = 1, Markers = [free, locked] });
            var vm = fixture.ViewModel;
            await vm.LoadCommand.ExecuteAsync(null);

            FreeMapPinStyle Style(FreeMapMarkerDto marker) =>
                FreeMapPinStyle.For(marker.Access, vm.SelectedMarker?.MarkerKey == marker.MarkerKey);
            Assert.Equal(freeCount, vm.FreeCountText);
            Assert.Equal(passCount, vm.PassCountText);
            Assert.False(vm.HasNoMarkers);
            Assert.Equal("pin_free", Style(free).ImageName);
            Assert.Equal("pin_pass", Style(locked).ImageName);
            Assert.True(Style(free).Priority > Style(locked).Priority);

            vm.SelectFirstMarkerCommand.Execute(FreeMapMarkerAccess.Locked);
            Assert.True(vm.IsLockedSelection);
            Assert.Null(vm.SelectedRecommendation);
            vm.CloseSelectionCommand.Execute(null);
            vm.SelectFirstMarkerCommand.Execute(FreeMapMarkerAccess.Unlocked);
            Assert.Equal(place, vm.SelectedRecommendation);
            vm.CloseSelectionCommand.Execute(null);
            vm.SelectMarker(free);
            Assert.Equal("pin_free_selected", Style(free).ImageName);
            Assert.Equal(place, vm.SelectedRecommendation);
            vm.SelectNextMarkerCommand.Execute(null);
            Assert.Equal("pin_free", Style(free).ImageName);
            Assert.Equal("pin_pass_selected", Style(locked).ImageName);
            Assert.True(Style(locked).Priority > Style(free).Priority);
            Assert.True(vm.IsLockedSelection);
            Assert.Null(vm.SelectedRecommendation);
            vm.SelectPreviousMarkerCommand.Execute(null);
            Assert.Equal("pin_pass", Style(locked).ImageName);
            Assert.Equal("pin_free_selected", Style(free).ImageName);
            vm.CloseSelectionCommand.Execute(null);
            Assert.True(vm.ShowMapSummary);
            Assert.Equal("pin_free", Style(free).ImageName);
        }
        finally { resources.SetCulture(previous); }
    }

    [Fact]
    public async Task Refresh_updates_access_for_the_same_pin_and_clears_the_legend_when_empty()
    {
        using var fixture = await Fixture.CreateAsync(warm: false);
        var place = new RecommendationDto(Guid.NewGuid(), Guid.NewGuid(), "Café", "Food", "Tokyo",
            "Coffee", [], "low", 35, 139, 20, null, null, Shared.ContentAccessLevel.Free, [], null);
        var marker = new FreeMapMarkerDto("same", 35, 139, FreeMapMarkerAccess.Unlocked, place);
        fixture.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(
            Preview with { UnlockedCount = 1, Markers = [marker] });
        var vm = fixture.ViewModel;
        await vm.LoadCommand.ExecuteAsync(null);
        vm.SelectMarker(marker);
        var locked = marker with { Access = FreeMapMarkerAccess.Locked, Recommendation = null };
        fixture.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(
            Preview with { LockedCount = 1, Markers = [locked] });
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.True(vm.IsLockedSelection);
        Assert.Null(vm.SelectedRecommendation);
        Assert.Equal("pin_pass_selected", FreeMapPinStyle.For(vm.SelectedMarker!.Access, true).ImageName);
        vm.CloseSelectionCommand.Execute(null);
        vm.SelectMarker(marker);
        Assert.True(vm.IsLockedSelection);
        Assert.Null(vm.SelectedRecommendation);
        vm.CloseSelectionCommand.Execute(null);
        Assert.True(vm.HasMarkers);
        Assert.False(vm.SelectFirstMarkerCommand.CanExecute(FreeMapMarkerAccess.Unlocked));
        Assert.StartsWith("0 ", vm.FreeCountText);
        fixture.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.True(vm.HasNoMarkers);
        Assert.False(vm.HasMarkers);
        vm.SelectMarker(marker);
        Assert.False(vm.HasSelection);
    }

    [Fact]
    public async Task Locked_marker_keeps_catalog_coordinates_and_clears_on_withdrawal()
    {
        using var fixture = await Fixture.CreateAsync(warm: false);
        var pin = new FreeMapMarkerDto("opaque", 35.681236m, 139.767125m, FreeMapMarkerAccess.Locked, null);
        fixture.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { LockedCount = 1, Markers = [pin] });
        await fixture.ViewModel.LoadCommand.ExecuteAsync(null);
        fixture.ViewModel.SelectMarker(Assert.Single(fixture.ViewModel.Preview!.Markers));
        Assert.True(fixture.ViewModel.IsLockedSelection);
        Assert.Null(fixture.ViewModel.SelectedRecommendation);
        Assert.Equal(pin, fixture.ViewModel.SelectedMarker);
        fixture.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview);
        await fixture.ViewModel.RefreshCommand.ExecuteAsync(null);
        Assert.Null(fixture.ViewModel.SelectedMarker);
        Assert.False(fixture.ViewModel.HasMarkers);
        Assert.True(fixture.ViewModel.ShowMapSummary);
    }

    [Theory]
    [InlineData("account")]
    [InlineData("trip")]
    [InlineData("cancel")]
    public async Task Delayed_token_cannot_clear_a_new_session_or_start_refresh_after_cancel(string change)
    {
        using var fixture = await Fixture.CreateAsync(warm: false);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        SecureStorage.Default.BeforeGet = key =>
        {
            if (!key.StartsWith("auth_token", StringComparison.Ordinal)) return Task.CompletedTask;
            entered.TrySetResult(); return release.Task;
        };
        try
        {
            var refresh = fixture.ViewModel.RefreshCommand.ExecuteAsync(null);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var expected = fixture.Session;
            if (change == "cancel") fixture.ViewModel.CancelLoading();
            else
            {
                expected = fixture.Session with { UserId = change == "account" ? Guid.NewGuid() : fixture.Session.UserId,
                    TripId = Guid.NewGuid(), Token = "current-token" };
                await fixture.Sessions.SaveAsync(expected);
            }
            release.TrySetResult();
            await refresh.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(fixture.Sessions.HasSession);
            Assert.Equal(expected.UserId, fixture.Sessions.CurrentUserId);
            Assert.Equal(expected.TripId, fixture.Sessions.CurrentTripId);
            Assert.Empty(Shell.Current.Navigations);
            Assert.Equal(0, fixture.Sync.VersionRequests);
            Assert.Equal(0, fixture.Api.CitiesRequests);
            Assert.Equal(0, fixture.Api.CityRequests);
            Assert.Equal(0, fixture.Cache.Writes);
            if (change == "cancel") Assert.False(fixture.ViewModel.HasError);
        }
        finally { SecureStorage.Default.BeforeGet = null; release.TrySetResult(); }
    }

    [Theory]
    [InlineData("account")]
    [InlineData("trip")]
    [InlineData("cancel")]
    public async Task Delayed_version_sync_cannot_refresh_a_city_for_a_changed_context_or_after_cancel(string change)
    {
        using var fixture = await Fixture.CreateAsync(warm: true);
        var cityRequests = fixture.Api.CityRequests;
        var writes = fixture.Cache.Writes;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Sync.Synchronize = _ => { entered.TrySetResult(); return release.Task; };
        try
        {
            var refresh = fixture.ViewModel.RefreshCommand.ExecuteAsync(null);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (change == "cancel") fixture.ViewModel.CancelLoading();
            else await fixture.Sessions.SaveAsync(fixture.Session with
            {
                UserId = change == "account" ? Guid.NewGuid() : fixture.Session.UserId,
                TripId = Guid.NewGuid(), Token = "current-token"
            });
            release.TrySetResult(); await refresh.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(1, fixture.Sync.VersionRequests);
            Assert.Equal(cityRequests, fixture.Api.CityRequests);
            Assert.Equal(writes, fixture.Cache.Writes);
            Assert.Empty(Shell.Current.Navigations);
            Assert.True(fixture.Sessions.HasSession);
            if (change == "cancel") Assert.False(fixture.ViewModel.HasError);
        }
        finally { release.TrySetResult(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Background_revalidation_cannot_send_the_old_token_for_the_new_account_or_trip(bool changeAccount)
    {
        using var fixture = await Fixture.CreateAsync(warm: true);
        foreach (var key in fixture.Cache.Entries.Where(entry => entry.Value is OfflineCacheResult<FreeMapPreviewDto>)
                     .Select(entry => entry.Key).ToArray())
            fixture.Cache.Entries[key] = new OfflineCacheResult<FreeMapPreviewDto>(Preview, DateTimeOffset.UtcNow.AddMinutes(-6));
        fixture.RestartMap();
        var cityRequests = fixture.Api.CityRequests;
        var writes = fixture.Cache.Writes;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Sync.Synchronize = _ => { entered.TrySetResult(); return release.Task; };
        try
        {
            var load = fixture.ViewModel.LoadCommand.ExecuteAsync(null);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await fixture.Sessions.SaveAsync(fixture.Session with
            {
                UserId = changeAccount ? Guid.NewGuid() : fixture.Session.UserId,
                TripId = Guid.NewGuid(), Token = "current-token"
            });
            release.TrySetResult(); await load.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(1, fixture.Sync.VersionRequests);
            Assert.Equal(cityRequests, fixture.Api.CityRequests);
            Assert.Equal(writes, fixture.Cache.Writes);
            Assert.Empty(Shell.Current.Navigations);
            Assert.True(fixture.Sessions.HasSession);
        }
        finally { release.TrySetResult(); }
    }

    [Fact]
    public async Task Refresh_skips_an_unusable_cached_slug_and_loads_the_new_city_once()
    {
        using var fixture = await Fixture.CreateAsync(warm: false);
        fixture.Api.FetchCities = () => Task.FromResult<IReadOnlyList<FreeMapCityDto>?>([City with { Slug = " " }]);
        await fixture.Store.RefreshCitiesAsync(fixture.Session.Token);
        fixture.Api.FetchCities = () => Task.FromResult<IReadOnlyList<FreeMapCityDto>?>([City]);
        await fixture.ViewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(City, fixture.ViewModel.SelectedCity);
        Assert.Equal(2, fixture.Api.CitiesRequests);
        Assert.Equal(1, fixture.Api.CityRequests);
        Assert.False(fixture.ViewModel.HasError);
    }

    [Theory]
    [InlineData(false, "es", "Todavía no hay ciudades disponibles para el mapa.")]
    [InlineData(true, "en-US", "No cities are available on the map yet.")]
    public async Task Empty_city_lists_keep_retry_available_until_a_city_without_markers_loads(
        bool reopen, string culture, string expectedMessage)
    {
        using var fixture = await Fixture.CreateAsync(warm: false);
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(culture);
            fixture.Api.FetchCities = () => Task.FromResult<IReadOnlyList<FreeMapCityDto>?>([]);
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                var vm = fixture.ViewModel;
                await vm.LoadCommand.ExecuteAsync(null);
                Assert.Equal(attempt, fixture.Api.CitiesRequests);
                Assert.Equal(0, fixture.Api.CityRequests);
                Assert.Empty(vm.Cities);
                Assert.Null(vm.SelectedCity);
                Assert.False(vm.HasPreview);
                Assert.True(vm.ShowMapSummary);
                Assert.False(vm.HasNoMarkers);
                Assert.True(vm.HasError);
                Assert.Equal(expectedMessage, vm.ErrorMessage);
                Assert.False(vm.IsBusy);
                Assert.True(vm.LoadCommand.CanExecute(null));
                if (reopen)
                {
                    fixture.RestartMap();
                    var cached = await fixture.Store.GetCachedCitiesAsync();
                    Assert.NotNull(cached);
                    Assert.Empty(cached.Value);
                }
            }

            fixture.Api.FetchCities = () => Task.FromResult<IReadOnlyList<FreeMapCityDto>?>([City]);
            var recovered = fixture.ViewModel;
            await recovered.LoadCommand.ExecuteAsync(null);
            Assert.Equal(City, Assert.Single(recovered.Cities));
            Assert.Equal(City, recovered.SelectedCity);
            Assert.True(recovered.HasPreview);
            Assert.True(recovered.HasNoMarkers);
            Assert.True(recovered.ShowMapSummary);
            Assert.False(recovered.HasError);
            await recovered.LoadCommand.ExecuteAsync(null);
            Assert.Equal(3, fixture.Api.CitiesRequests);
            Assert.Equal(1, fixture.Api.CityRequests);
        }
        finally { resources.SetCulture(previous); }
    }

    [Theory]
    [InlineData("account")]
    [InlineData("trip")]
    [InlineData("cancel")]
    public async Task Delayed_city_list_after_an_empty_cache_cannot_repopulate_a_cancelled_or_changed_map(string change)
    {
        using var fixture = await Fixture.CreateAsync(warm: false);
        fixture.Api.FetchCities = () => Task.FromResult<IReadOnlyList<FreeMapCityDto>?>([]);
        await fixture.ViewModel.LoadCommand.ExecuteAsync(null);
        fixture.RestartMap();
        var vm = fixture.ViewModel;
        var writes = fixture.Cache.Writes;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var response = new TaskCompletionSource<IReadOnlyList<FreeMapCityDto>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Api.FetchCities = () => { entered.TrySetResult(); return response.Task; };
        try
        {
            var retry = vm.LoadCommand.ExecuteAsync(null);
            await Task.WhenAny(entered.Task, retry).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(2, fixture.Api.CitiesRequests);
            // A second consumer can finish the shared request after the page stops waiting.
            var shared = fixture.Store.RefreshCitiesAsync(fixture.Session.Token);
            if (change == "cancel")
            {
                vm.CancelLoading();
                await retry.WaitAsync(TimeSpan.FromSeconds(5));
            }
            else
            {
                await fixture.Sessions.SaveAsync(fixture.Session with
                {
                    UserId = change == "account" ? Guid.NewGuid() : fixture.Session.UserId,
                    TripId = Guid.NewGuid(), Token = "current-token"
                });
            }
            response.SetResult([City]);
            var result = await shared.WaitAsync(TimeSpan.FromSeconds(5));
            await retry.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(2, fixture.Api.CitiesRequests);
            Assert.Equal(0, fixture.Api.CityRequests);
            Assert.Empty(vm.Cities);
            Assert.Null(vm.SelectedCity);
            Assert.Null(vm.Preview);
            Assert.False(vm.IsBusy);
            Assert.False(vm.HasError);
            Assert.Empty(Shell.Current.Navigations);
            if (change == "cancel")
            {
                Assert.NotNull(result);
                Assert.Equal(City, Assert.Single(result));
            }
            else
            {
                Assert.Null(result);
                Assert.Equal(writes, fixture.Cache.Writes);
                Assert.Null(await fixture.Store.GetCachedCitiesAsync());
            }
        }
        finally { response.TrySetResult(null); }
    }

    private sealed class Fixture : IDisposable
    {
        public AuthSessionService Sessions { get; } = new();
        public AuthSessionDto Session { get; private init; } = null!;
        public TravelCompanionApiClient Api { get; } = new();
        public OfflineCacheService Cache { get; } = new();
        public OfflineSyncCoordinator Sync { get; } = new();
        public FreeMapStore Store { get; private set; } = null!;
        public FreeMapViewModel ViewModel { get; private set; } = null!;
        private Shell PreviousShell { get; } = Shell.Current;

        public static async Task<Fixture> CreateAsync(bool warm)
        {
            var fixture = new Fixture { Session = new(Guid.NewGuid(), "free-map@example.test", "Traveler", false,
                "original-token", Guid.NewGuid()) };
            await fixture.Sessions.SaveAsync(fixture.Session);
            fixture.Api.FetchCities = () => Task.FromResult<IReadOnlyList<FreeMapCityDto>?>([City]);
            fixture.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview);
            fixture.Store = new(fixture.Api, fixture.Cache, new(), fixture.Sessions);
            fixture.ViewModel = new(fixture.Sessions, fixture.Store, fixture.Sync);
            Shell.Current = new();
            if (warm)
            {
                await fixture.Store.RefreshCitiesAsync("original-token");
                await fixture.Store.RefreshCityAsync("original-token", City.Slug);
                await fixture.ViewModel.LoadCommand.ExecuteAsync(null);
                Assert.Same(Preview, fixture.ViewModel.Preview);
            }
            return fixture;
        }
        public void RestartMap()
        {
            ViewModel.ResetForNewSession();
            Store = new(Api, Cache, new(), Sessions);
            ViewModel = new(Sessions, Store, Sync);
        }
        public void Dispose()
        {
            SecureStorage.Default.BeforeGet = null;
            ViewModel.ResetForNewSession(); Sessions.Clear(); Shell.Current = PreviousShell;
        }
    }
}
