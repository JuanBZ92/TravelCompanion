using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class FreeMapViewModelTests
{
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
    private static readonly FreeMapCityDto Kyoto = City with { Slug = "kyoto", Name = "Kyoto", SortOrder = 1 };
    private static readonly FreeMapCityDto Osaka = City with { Slug = "osaka", Name = "Osaka", SortOrder = 2 };
    private static readonly RecommendationDto Place = new(Guid.NewGuid(), Guid.NewGuid(), "Kiyomizu", "Temple", "Higashiyama",
        "A view across the city.", [], "low", 35, 139, 20, null, null, Shared.ContentAccessLevel.Free, [], null);
    private static readonly FreeMapMarkerDto Free = new("free", 35, 139, FreeMapMarkerAccess.Unlocked, Place);
    private static readonly FreeMapMarkerDto Locked = new("locked", 35, 139, FreeMapMarkerAccess.Locked, null);

    [Fact]
    public async Task Reconnecting_while_Maps_is_open_refreshes_Kyoto_without_losing_the_sheet_or_disabling_filters()
    {
        using var f = await Fixture.CreateAsync(warm: false);
        var vm = f.ViewModel;
        var kyoto = Preview with { City = Kyoto, UnlockedCount = 1, LockedCount = 1, Markers = [Free, Locked] };
        f.Api.FetchCities = () => Task.FromResult<IReadOnlyList<FreeMapCityDto>?>([City, Kyoto]);
        await vm.LoadCommand.ExecuteAsync(null);
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(kyoto);
        vm.SelectedCity = Kyoto;
        vm.SelectMarker(Free);
        var epoch = vm.CatalogEpoch;
        var updated = Free with { Recommendation = Place with { Title = "Updated temple" } };
        GoogleMapsLauncher.OpenRecommendation = async _ =>
        {
            f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(kyoto with { Markers = [updated, Locked] });
            await f.Store.InvalidateCatalogAsync();
            return true;
        };
        await vm.OpenSelectedMapCommand.ExecuteAsync(null);
        Assert.Equal(Kyoto, vm.SelectedCity);
        Assert.Equal(epoch, vm.CatalogEpoch);
        Assert.Equal(updated, vm.SelectedMarker);
        Assert.Equal("Updated temple", vm.SelectedRecommendation?.Title);
        Assert.False(vm.IsBusy);
        vm.CloseSelectionCommand.Execute(null);
        vm.FilterCommand.Execute(FreeMapMarkerAccess.Locked);
        vm.SelectMarker(Locked);
        Assert.True(vm.IsLockedSelection);
        await f.Store.InvalidateCatalogAsync();
        Assert.True(vm.IsPassFilter);
        Assert.True(vm.IsLockedSelection);
        vm.FilterCommand.Execute(FreeMapMarkerAccess.Unlocked);
        vm.SelectMarker(updated);
        Assert.Equal(updated, vm.SelectedMarker);
        Assert.False(vm.HasError);
        Assert.Equal(4, f.Api.CityRequests);
        Assert.Equal(3, f.Api.CitiesRequests);
        Assert.Equal(0, f.Sync.VersionRequests);
    }

    [Fact]
    public async Task Invalidation_during_refresh_supersedes_the_waiter_and_cannot_reopen_a_withdrawn_place()
    {
        using var f = await Fixture.CreateAsync(warm: false);
        var vm = f.ViewModel;
        var initial = Preview with { Markers = [Free], UnlockedCount = 1 };
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(initial);
        await vm.LoadCommand.ExecuteAsync(null);
        vm.SelectMarker(Free);
        var late = new TaskCompletionSource<FreeMapPreviewDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.FetchCity = () => late.Task;
        var refreshing = vm.RefreshCommand.ExecuteAsync(null);
        var shared = f.Store.RefreshCityAsync(f.Session.Token, City.Slug);
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with
        {
            Markers = [Locked with { MarkerKey = Free.MarkerKey }], LockedCount = 1
        });
        await f.Store.InvalidateCatalogAsync();
        await refreshing.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(vm.IsPassFilter);
        Assert.False(vm.HasSelection);
        late.SetResult(initial);
        Assert.Null(await shared);
        Assert.Null(vm.SelectedRecommendation);
        Assert.Equal(3, f.Api.CityRequests);
        Assert.Equal(1, f.Sync.VersionRequests);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task Hidden_map_defers_reload_and_denied_reload_never_restarts_itself()
    {
        using var f = await Fixture.CreateAsync(warm: true);
        var vm = f.ViewModel;
        vm.CancelCityLoad();
        await f.Store.InvalidateCatalogAsync();
        Assert.Equal(1, f.Api.CityRequests);
        f.Api.FetchCity = () => throw new HttpRequestException("access", null, System.Net.HttpStatusCode.Forbidden);
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.True(vm.HasError);
        Assert.False(vm.HasPreview);
        Assert.Empty(vm.VisibleMarkers);
        await f.Store.InvalidateCatalogAsync();
        Assert.Equal(2, f.Api.CityRequests);
        Assert.Equal(2, f.Api.CitiesRequests);
        Assert.False(vm.HasPreview);
    }

    [Fact]
    public async Task Refresh_that_observes_its_own_catalog_change_does_not_repeat_version_sync()
    {
        using var f = await Fixture.CreateAsync(warm: true);
        f.Sync.Synchronize = _ => f.Store.InvalidateCatalogAsync();
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { Markers = [Free], UnlockedCount = 1 });
        await f.ViewModel.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(1, f.Sync.VersionRequests);
        Assert.Equal(2, f.Api.CityRequests);
        Assert.Equal(Free, Assert.Single(f.ViewModel.VisibleMarkers));
        Assert.False(f.ViewModel.IsBusy);
        Assert.False(f.ViewModel.HasError);
    }

    [Fact]
    public async Task Free_quota_sync_advances_the_session_version_but_still_refreshes_the_same_catalog()
    {
        using var f = await Fixture.CreateAsync(warm: true);
        var epoch = f.ViewModel.CatalogEpoch;
        f.Sync.Synchronize = _ =>
        {
            f.Sessions.ApplyTrialAccess(new(true, TrialAccessState.NotStarted, null, null, 2, 0, "USD", null));
            return Task.CompletedTask;
        };
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { Markers = [Free], UnlockedCount = 1 });
        await f.ViewModel.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(Free, Assert.Single(f.ViewModel.VisibleMarkers));
        Assert.Equal(epoch, f.ViewModel.CatalogEpoch);
        Assert.Equal(2, f.Api.CityRequests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pending_maps_action_cannot_open_after_navigation_or_switching_to_a_paid_trip(bool paid)
    {
        using var f = await Fixture.CreateAsync(warm: false);
        var vm = f.ViewModel;
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { Markers = [Free], UnlockedCount = 1 });
        await vm.LoadCommand.ExecuteAsync(null);
        vm.SelectMarker(Free);
        var epoch = vm.CatalogEpoch;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var maps = 0;
        GoogleMapsLauncher.OpenRecommendation = _ => { maps++; return Task.FromResult(true); };
        SecureStorage.Default.BeforeGet = _ => { entered.TrySetResult(); return release.Task; };
        try
        {
            var action = vm.OpenSelectedMapCommand.ExecuteAsync(null);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (paid)
            {
                await f.Sessions.SaveAsync(f.Session with
                {
                    Token = "paid-token", TripId = Guid.NewGuid(), AccessMode = Shared.SessionAccessMode.Trip,
                    ExperienceMode = ExperienceMode.CuratedPremium
                });
                await vm.LoadCommand.ExecuteAsync(null);
                Assert.Empty(vm.VisibleMarkers);
                Assert.Empty(vm.CityOptions);
                Assert.Null(vm.SelectedRecommendation);
            }
            else vm.CancelCityLoad();
            release.TrySetResult();
            await action;
            Assert.Equal(0, maps);
            Assert.Equal(paid, vm.CatalogEpoch > epoch);
            Assert.Empty(Shell.Current.Navigations);
            Assert.Equal(1, f.Api.CityRequests);
            Assert.True(f.Sessions.HasSession);
        }
        finally { release.TrySetResult(); }
    }

    [Fact]
    public async Task Pass_only_city_picker_reads_local_totals_once_and_never_fetches_unknown_cities_until_selected()
    {
        using var f = await Fixture.CreateAsync(warm: false);
        f.Api.FetchCities = () => Task.FromResult<IReadOnlyList<FreeMapCityDto>?>([City, Kyoto, Osaka]);
        var pass = Preview with
        {
            LockedCount = 65, Markers = Enumerable.Range(1, 65).Select(index => Locked with { MarkerKey = $"p-{index}" }).ToArray()
        };
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { City = Kyoto });
        await f.Store.RefreshCityAsync(f.Session.Token, Kyoto.Slug);
        f.RestartMap();
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(pass);
        var vm = f.ViewModel;
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.True(vm.IsCityPickerOpen);
        Assert.False(vm.ShowMapSummary);
        Assert.True(vm.IsPassFilter);
        Assert.Equal(3, vm.CityOptions.Count);
        var current = Assert.Single(vm.CityOptions, option => option.IsCurrent);
        Assert.Equal(City, current.City);
        Assert.Contains("65", current.CountText);
        Assert.Contains(City.Name, vm.StayInCityText);
        Assert.Contains(City.Name, vm.CityPickerHelpText);
        Assert.True(vm.CityOptions[1].HasCounts);
        Assert.StartsWith("0 ", vm.CityOptions[1].CountText);
        Assert.False(vm.CityOptions[2].HasCounts);
        Assert.Equal(Osaka.Name, vm.CityOptions[2].Name);
        Assert.True(vm.TryCloseOverlay());
        Assert.False(vm.TryCloseOverlay());
        Assert.True(vm.ShowCityPickerAction);
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.False(vm.IsCityPickerOpen);
        await vm.OpenCityPickerCommand.ExecuteAsync(null);
        vm.ChooseCityCommand.Execute(City);
        Assert.False(vm.IsCityPickerOpen);
        vm.SelectMarker(vm.VisibleMarkers[0]);
        Assert.True(vm.IsLockedSelection);
        await vm.ExploreFreeCommand.ExecuteAsync(null);
        Assert.False(vm.HasSelection);
        Assert.True(vm.IsCityPickerOpen);
        Assert.Equal(1, f.Api.CitiesRequests);
        Assert.Equal(2, f.Api.CityRequests);
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { City = Osaka, Markers = [Free], UnlockedCount = 1 });
        vm.ChooseCityCommand.Execute(Osaka);
        Assert.True(vm.IsFreeFilter);
        Assert.False(vm.IsCityPickerOpen);
        Assert.Equal(Osaka, vm.Preview?.City);
        Assert.Equal(3, f.Api.CityRequests);
        Assert.Equal(1, f.Api.CitiesRequests);
    }

    [Fact]
    public async Task Picker_is_not_offered_for_a_single_city_or_an_empty_preview()
    {
        using var f = await Fixture.CreateAsync(warm: false);
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { LockedCount = 1, Markers = [Locked] });
        var vm = f.ViewModel;
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.False(vm.CanExploreFree);
        Assert.False(vm.CanChangeCity);
        Assert.False(vm.ShowCityPickerAction);
        vm.SelectMarker(Locked);
        await vm.ExploreFreeCommand.ExecuteAsync(null);
        Assert.False(vm.IsCityPickerOpen);
        Assert.True(vm.TryCloseOverlay());
        Assert.False(vm.HasSelection);
        await f.Store.ClearAsync();
        f.Api.FetchCities = () => Task.FromResult<IReadOnlyList<FreeMapCityDto>?>([City, Kyoto]);
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview);
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.True(vm.CanChangeCity);
        Assert.True(vm.HasNoMarkers);
        Assert.False(vm.IsCityPickerOpen);
        Assert.False(vm.ShowCityPickerAction);
        Assert.False(vm.HasError);
    }

    [Theory]
    [InlineData("es", "Ver 2 lugares gratis")]
    [InlineData("en-US", "See 2 free places")]
    public async Task Explore_free_closes_the_locked_sheet_and_selects_the_free_filter(string culture, string label)
    {
        using var f = await Fixture.CreateAsync(warm: false);
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(culture);
            f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with
                { Markers = [Free, Locked, Free with { MarkerKey = "second" }], UnlockedCount = 2, LockedCount = 1 });
            var vm = f.ViewModel;
            await vm.LoadCommand.ExecuteAsync(null);
            vm.FilterCommand.Execute(FreeMapMarkerAccess.Locked);
            vm.SelectMarker(Locked);
            Assert.Equal(label, vm.ExploreFreeText);
            Assert.Contains(City.Name, vm.LockedHelpText);
            Assert.Contains("2", vm.LockedHelpText);
            await vm.ExploreFreeCommand.ExecuteAsync(null);
            Assert.True(vm.IsFreeFilter);
            Assert.False(vm.HasSelection);
            Assert.False(vm.IsCityPickerOpen);
            Assert.Equal(2, vm.VisibleMarkers.Count);
            Assert.Equal(1, f.Api.CityRequests);
        }
        finally { resources.SetCulture(previous); }
    }

    [Theory]
    [InlineData("es", "Templo", "Ver 1 lugar gratis")]
    [InlineData("en-US", "Temple", "See 1 free place")]
    public async Task Free_sheet_localizes_type_and_skips_duplicate_text_and_missing_duration(
        string culture, string category, string freeLabel)
    {
        using var f = await Fixture.CreateAsync(warm: false);
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(culture);
            var duplicate = Free with
            {
                Recommendation = Place with
                {
                    Description = category + ".",
                    ExtraDescription = culture == "es" ? "Temple" : "Templo",
                    SuggestedDurationMinutes = 0
                }
            };
            var longText = new string('a', 500);
            var detailed = Free with { MarkerKey = "other", Recommendation = Place with { Description = longText, ExtraDescription = longText } };
            f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with
                { Markers = [duplicate, Locked], UnlockedCount = 1, LockedCount = 1 });
            var vm = f.ViewModel;
            await vm.LoadCommand.ExecuteAsync(null);
            vm.SelectMarker(duplicate);
            Assert.Equal(category, vm.SelectedRecommendationType);
            Assert.False(vm.HasSelectedDuration);
            Assert.Equal($"{category}  ·  {resources["KyotoFreeLabel"]}", vm.SelectedSummaryText);
            Assert.False(vm.HasSelectedDescription);
            Assert.Equal(freeLabel, vm.ExploreFreeText);
            f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with
                { Markers = [detailed], UnlockedCount = 1 });
            await vm.RefreshCommand.ExecuteAsync(null);
            vm.SelectMarker(detailed);
            Assert.Equal(longText, vm.SelectedDescription);
            Assert.Equal("20 min", vm.SelectedDurationText);
            Assert.Equal($"{category}  ·  20 min  ·  {resources["KyotoFreeLabel"]}", vm.SelectedSummaryText);
            Assert.False(vm.CanBrowseMarkers);
        }
        finally { resources.SetCulture(previous); }
    }

    [Theory]
    [InlineData("Museum", "Museo.")]
    [InlineData("Museo", "Museum")]
    public async Task Translated_category_alone_never_displaces_the_actual_description(string type, string description)
    {
        using var f = await Fixture.CreateAsync(warm: false);
        const string useful = "Un patio de piedras detrás de la galería.";
        var marker = Free with
        {
            Recommendation = Place with { RefinedType = type, Description = description, ExtraDescription = useful }
        };
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with
            { Markers = [marker, Locked], UnlockedCount = 1, LockedCount = 1 });
        await f.ViewModel.LoadCommand.ExecuteAsync(null);
        f.ViewModel.SelectMarker(marker);
        Assert.Equal(useful, f.ViewModel.SelectedDescription);
    }

    [Fact]
    public async Task Restricted_payload_is_removed_before_caching_or_showing_any_pin_or_opening_a_private_action()
    {
        using var f = await Fixture.CreateAsync(warm: false);
        var vm = f.ViewModel;
        var bad = Free with { Recommendation = Place with { AccessLevel = Shared.ContentAccessLevel.Paid } };
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with
        {
            Markers = [Locked with { Recommendation = Place }, bad], UnlockedCount = 1, LockedCount = 1,
            ContactUrl = "file:///not-allowed"
        });
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.False(vm.HasContactUrl);
        Assert.Equal(0, vm.Preview!.UnlockedCount);
        Assert.Equal(2, vm.Preview.LockedCount);
        var stored = Assert.Single(f.Cache.Entries.Values.OfType<OfflineCacheResult<FreeMapPreviewDto>>());
        Assert.All(stored.Value.Markers, pin => Assert.Null(pin.Recommendation));
        vm.SelectMarker(vm.VisibleMarkers[0]);
        Assert.True(vm.IsLockedSelection);
        Assert.Null(vm.SelectedRecommendation);
        Assert.Empty(vm.SelectedDescription);
        Assert.Empty(vm.SelectedRecommendationType);
        Assert.Empty(vm.SelectedSummaryText);
        Assert.Empty(vm.SelectedDurationText);
        var requests = 0;
        GoogleMapsLauncher.OpenRecommendation = _ => { requests++; return Task.FromResult(true); };
        await vm.OpenSelectedMapCommand.ExecuteAsync(null);
        await vm.AddSelectedToItineraryCommand.ExecuteAsync(null);
        Assert.Equal(0, requests);
        Assert.Empty(Shell.Current.Navigations);
        await vm.RedeemPassCommand.ExecuteAsync(null);
        Assert.Equal("pass", Assert.Single(Shell.Current.Navigations).Route);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, true, true)]
    public async Task Failed_add_navigation_rolls_back_only_its_own_pending_action_and_allows_retry(
        bool requiresPass, bool cancelled, bool replaced)
    {
        using var f = await Fixture.CreateAsync(warm: false);
        await f.Sessions.SaveAsync(f.Session with
        {
            TripId = null, Capabilities = new(false, false, !requiresPass, false, true)
        });
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { Markers = [Free], UnlockedCount = 1 });
        var vm = f.ViewModel;
        await vm.LoadCommand.ExecuteAsync(null);
        vm.SelectMarker(Free);
        var pending = new PendingItineraryActionStore();
        var map = new MapViewModel(f.Sessions, new(), pending, f.Api, NullLogger<MapViewModel>.Instance);
        using var services = new ServiceCollection().AddSingleton(map).BuildServiceProvider();
        var previous = MauiProgram.Services;
        var opened = 0;
        PendingItineraryActionStore.PendingItineraryAction? replacement = null;
        Task Open()
        {
            opened++;
            if (opened > 1) return Task.CompletedTask;
            if (replaced)
            {
                pending.Set(Place);
                replacement = pending.Action;
            }
            if (cancelled) throw new OperationCanceledException();
            throw new InvalidOperationException("Failed to open");
        }
        try
        {
            MauiProgram.Services = services;
            if (requiresPass) PaywallNavigation.OnOpen = (_, _) => Open();
            else BuilderSetupNavigation.OnOpen = Open;
            await vm.AddSelectedToItineraryCommand.ExecuteAsync(null);
            Assert.Equal(1, opened);
            Assert.Equal(!cancelled, vm.HasError);
            Assert.Same(replacement, pending.Action);
            Assert.Equal(Free, vm.SelectedMarker);
            await vm.AddSelectedToItineraryCommand.ExecuteAsync(null);
            Assert.Equal(2, opened);
            Assert.False(vm.HasError);
            Assert.Equal(Place, pending.Recommendation);
        }
        finally { MauiProgram.Services = previous; }
    }

    [Theory]
    [InlineData("original")]
    [InlineData("replacement")]
    [InlineData("adaptation")]
    public async Task Cancelling_setup_from_a_free_place_drops_only_the_initial_request(string action)
    {
        using var f = await Fixture.CreateAsync(warm: false);
        await f.Sessions.SaveAsync(f.Session with { TripId = null, Capabilities = new(false, false, true, false, true) });
        var start = new DateOnly(2026, 12, 1);
        f.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(
            new(false, null, 0, start, start.AddDays(6), "japan", "Asia/Tokyo", []));
        var pending = new PendingItineraryActionStore();
        var map = new MapViewModel(f.Sessions, new(), pending, f.Api, NullLogger<MapViewModel>.Instance);
        var store = new BuilderTripStore(f.Api, f.Sessions, f.Cache, new(), NullLogger<BuilderTripStore>.Instance);
        BuilderSetupViewModel? setup = null;
        BuilderSetupNavigation.OnOpen = () =>
        {
            setup = new(f.Api, f.Sessions, pending, new(), new(), store, new());
            return setup.LoadSetupCommand.ExecuteAsync(null);
        };
        var closes = 0;
        BuilderSetupNavigation.OnClose = () => { closes++; return Task.CompletedTask; };
        await map.AddFreePlaceAsync(Place);
        Assert.NotNull(setup);
        Assert.False(setup.HasError, setup.ErrorMessage);
        Assert.Equal(Place, pending.Recommendation);
        if (action == "replacement") pending.Set(Place);
        if (action == "adaptation") pending.SetAdaptation(start, "Kyoto", "weather", null);
        var current = pending.Action;
        await setup.CancelCommand.ExecuteAsync(null);
        Assert.Equal(1, closes);
        Assert.Empty(Shell.Current.Navigations);
        Assert.Same(action == "replacement" ? current : null, pending.Action);
        Assert.Equal(action == "adaptation", pending.Adaptation is not null);
    }

    [Fact]
    public async Task Paid_map_limit_still_routes_to_pass_and_preserves_the_pending_recommendation()
    {
        using var f = await Fixture.CreateAsync(warm: false);
        await f.Sessions.SaveAsync(f.Session with
        {
            AccessMode = Shared.SessionAccessMode.Trip, ExperienceMode = ExperienceMode.CuratedPremium,
            Capabilities = new(true, true, false, true, false)
        });
        var pending = new PendingItineraryActionStore();
        var bootstrap = new MobileBootstrapStore
        {
            Value = new(DateTimeOffset.UtcNow, new(Place.DestinationId, "Tokyo", "tokyo", "JP", "", ""),
                new(f.Session.UserId, "", "", [], [], [], []), [Place], [], null)
        };
        var map = new MapViewModel(f.Sessions, bootstrap, pending, f.Api, NullLogger<MapViewModel>.Instance);
        await map.EnsureLoadedAsync();
        await map.AddToItineraryCommand.ExecuteAsync(Place);
        var navigation = Assert.Single(Shell.Current.Navigations);
        Assert.Equal("pass", navigation.Route);
        Assert.Equal(PaywallEntryPoint.Map, navigation.Parameters["EntryPoint"]);
        Assert.Same(Place, pending.Recommendation);
    }

    [Theory]
    [InlineData(true, "ItineraryItemEditorPage")]
    [InlineData(false, "pass")]
    public async Task Add_uses_the_real_map_route_without_loading_a_paid_catalog_and_rechecks_free_limits(
        bool editable, string expected)
    {
        using var f = await Fixture.CreateAsync(warm: false);
        var vm = f.ViewModel;
        await f.Sessions.SaveAsync(f.Session with
        {
            AccessMode = Shared.SessionAccessMode.FreeMapPreview, ExperienceMode = ExperienceMode.SelfServiceBuilder,
            Capabilities = new(false, false, editable, false, false)
        });
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { Markers = [Free], UnlockedCount = 1 });
        await vm.LoadCommand.ExecuteAsync(null);
        vm.SelectMarker(Free);
        var pending = new PendingItineraryActionStore();
        var map = new MapViewModel(f.Sessions, new(), pending, f.Api, NullLogger<MapViewModel>.Instance);
        using var services = new ServiceCollection().AddSingleton(map).BuildServiceProvider();
        var previous = MauiProgram.Services;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            MauiProgram.Services = services;
            SecureStorage.Default.BeforeGet = _ => { entered.TrySetResult(); return release.Task; };
            var first = vm.AddSelectedToItineraryCommand.ExecuteAsync(null);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await vm.AddSelectedToItineraryCommand.ExecuteAsync(null);
            release.TrySetResult();
            await first;
            var destination = Assert.Single(Shell.Current.Navigations);
            Assert.Equal(expected, destination.Route);
            Assert.Equal(Place, editable ? destination.Parameters["Recommendation"] : pending.Recommendation);
            f.Sessions.ExpireIfCurrent(f.Sessions.ContextVersion);
            await vm.AddSelectedToItineraryCommand.ExecuteAsync(null);
            Assert.Single(Shell.Current.Navigations);
            Assert.Null(vm.SelectedRecommendation);
        }
        finally { MauiProgram.Services = previous; release.TrySetResult(); }
    }

    [Fact]
    public async Task Maps_failure_cancel_and_retry_keep_the_authorized_destination_and_sheet()
    {
        using var f = await Fixture.CreateAsync(warm: false);
        var vm = f.ViewModel;
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { Markers = [Free], UnlockedCount = 1 });
        await vm.LoadCommand.ExecuteAsync(null);
        vm.SelectMarker(Free);
        var destinations = new List<RecommendationDto>();
        GoogleMapsLauncher.OpenRecommendation = place =>
        {
            destinations.Add(place);
            return destinations.Count == 2 ? throw new OperationCanceledException() : Task.FromResult(destinations.Count > 2);
        };
        await vm.OpenSelectedMapCommand.ExecuteAsync(null);
        Assert.Equal(LocalizationResourceManager.Instance["MapOpenFailed"], vm.ErrorMessage);
        await vm.RetryCommand.ExecuteAsync(null);
        Assert.False(vm.HasError);
        await vm.OpenSelectedMapCommand.ExecuteAsync(null);
        Assert.False(vm.HasError);
        Assert.Equal(Free, vm.SelectedMarker);
        Assert.Equal([Place, Place, Place], destinations);
        GoogleMapsLauncher.OpenRecommendation = _ => Task.FromResult(false);
        await vm.OpenSelectedMapCommand.ExecuteAsync(null);
        Assert.True(vm.HasError);
        vm.CloseSelectionCommand.Execute(null);
        Assert.False(vm.HasError);
    }

    [Fact]
    public async Task Mixed_map_restores_both_types_on_second_tap_and_on_city_change()
    {
        using var f = await Fixture.CreateAsync(warm: false);
        f.Api.FetchCities = () => Task.FromResult<IReadOnlyList<FreeMapCityDto>?>([City, Kyoto]);
        var mixed = Preview with { UnlockedCount = 1, LockedCount = 1, Markers = [Free, Locked] };
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(mixed);
        var vm = f.ViewModel;
        await vm.LoadCommand.ExecuteAsync(null);
        foreach (var filter in new[] { FreeMapMarkerAccess.Unlocked, FreeMapMarkerAccess.Locked })
        {
            Assert.True(vm.HasVisiblePassMarkers);
            vm.FilterCommand.Execute(filter);
            Assert.Equal(filter == FreeMapMarkerAccess.Locked, vm.HasVisiblePassMarkers);
            Assert.Equal(filter, Assert.Single(vm.VisibleMarkers).Access);
            vm.FilterCommand.Execute(filter);
            Assert.False(vm.IsFreeFilter || vm.IsPassFilter);
            Assert.Equal([Free, Locked], vm.VisibleMarkers);
        }
        Assert.Equal(1, f.Api.CityRequests);
        vm.FilterCommand.Execute(FreeMapMarkerAccess.Unlocked);
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(mixed with { City = Kyoto });
        vm.SelectedCity = Kyoto;
        Assert.Equal([Free, Locked], vm.VisibleMarkers);
        vm.SelectMarker(Free);
        Assert.NotNull(vm.SelectedRecommendation);
        vm.SelectMarker(Locked);
        Assert.True(vm.IsLockedSelection);
        Assert.Null(vm.SelectedRecommendation);
        Assert.Empty(vm.SelectedSummaryText);
        Assert.Empty(vm.SelectedDescription);
        Assert.Empty(Shell.Current.Navigations);
        await vm.ExploreFreeCommand.ExecuteAsync(null);
        Assert.Equal(Free, Assert.Single(vm.VisibleMarkers));
        Assert.False(vm.HasSelection);
    }

    [Fact]
    public async Task Filter_controls_all_markers_position_and_arrows_without_reloading()
    {
        using var f = await Fixture.CreateAsync(warm: false);
        var other = Free with { MarkerKey = "other", Recommendation = Place with { Title = "Other" } };
        var next = Locked with { MarkerKey = "next" };
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with
        {
            UnlockedCount = 2, LockedCount = 2, Markers = [Free, Locked, other, next]
        });
        var vm = f.ViewModel;
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.Equal([Free, Locked, other, next], vm.VisibleMarkers);
        vm.SelectMarker(Free);
        vm.SelectPreviousMarkerCommand.Execute(null);
        Assert.Equal(other, vm.SelectedMarker);
        Assert.Equal("2 / 2", vm.SelectedMarkerPosition);
        var changes = new List<string?>();
        vm.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        vm.FilterCommand.Execute(FreeMapMarkerAccess.Locked);
        Assert.Contains(nameof(vm.VisibleMarkers), changes);
        Assert.Equal([Locked, next], vm.VisibleMarkers);
        Assert.False(vm.HasSelection);
        vm.SelectMarker(next);
        vm.SelectNextMarkerCommand.Execute(null);
        Assert.Equal(Locked, vm.SelectedMarker);
        Assert.Equal("1 / 2", vm.SelectedMarkerPosition);
        Assert.Equal(1, f.Api.CityRequests);
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with
        {
            UnlockedCount = 1, LockedCount = 1, Markers = [Free, next]
        });
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.False(vm.HasSelection);
        Assert.Equal(next, Assert.Single(vm.VisibleMarkers));
    }

    [Fact]
    public async Task Tokyo_Kyoto_Osaka_out_of_order_never_replaces_the_latest_choice()
    {
        using var f = await Fixture.CreateAsync(warm: false);
        var vm = f.ViewModel;
        f.Api.FetchCities = () => Task.FromResult<IReadOnlyList<FreeMapCityDto>?>([City, Kyoto, Osaka]);
        var tokyo = new TaskCompletionSource<FreeMapPreviewDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var kyoto = new TaskCompletionSource<FreeMapPreviewDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.FetchCity = () => tokyo.Task;
        var load = vm.LoadCommand.ExecuteAsync(null);
        var tokyoShared = f.Store.RefreshCityAsync(f.Session.Token, City.Slug);
        f.Api.FetchCity = () => kyoto.Task;
        vm.SelectedCity = Kyoto;
        var kyotoShared = f.Store.RefreshCityAsync(f.Session.Token, Kyoto.Slug);
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { City = Osaka });
        vm.SelectedCity = Osaka;
        Assert.Equal(Osaka, vm.Preview?.City);
        kyoto.SetResult(Preview with { City = Kyoto });
        await kyotoShared;
        tokyo.SetResult(Preview);
        await Task.WhenAll(load, tokyoShared);
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.Equal(Osaka, vm.SelectedCity);
        Assert.Equal(Osaka, vm.Preview?.City);
        Assert.False(vm.IsBusy);
        Assert.False(vm.HasError);
        Assert.Equal(3, f.Api.CityRequests);
        Assert.Equal(0, f.Sync.VersionRequests);
    }

    [Theory]
    [InlineData(System.Net.HttpStatusCode.Unauthorized)]
    [InlineData(System.Net.HttpStatusCode.Forbidden)]
    public async Task Known_denial_with_an_open_sheet_clears_the_catalog_instead_of_showing_an_offline_copy(
        System.Net.HttpStatusCode status)
    {
        using var f = await Fixture.CreateAsync(warm: false);
        var vm = f.ViewModel;
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { UnlockedCount = 1, Markers = [Free] });
        await vm.LoadCommand.ExecuteAsync(null);
        vm.SelectMarker(Free);
        Assert.True(vm.HasSelection);
        f.Api.FetchCity = () => throw new HttpRequestException("access", null, status);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.False(vm.HasPreview);
        Assert.False(vm.HasSelection);
        Assert.True(vm.HasError);
        Assert.False(vm.HasStatus);
        Assert.Null(await f.Store.GetCachedCityAsync(City.Slug));
        Assert.Empty(f.Cache.Entries);
    }

    [Fact]
    public async Task Denied_shared_request_with_a_cancelled_waiter_still_removes_the_open_catalog()
    {
        using var f = await Fixture.CreateAsync(warm: true);
        var vm = f.ViewModel;
        var response = new TaskCompletionSource<FreeMapPreviewDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.FetchCity = () => response.Task;
        var refresh = vm.RefreshCommand.ExecuteAsync(null);
        var shared = f.Store.RefreshCityAsync(f.Session.Token, City.Slug);
        vm.CancelCityLoad();
        await refresh.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(vm.HasPreview);
        response.SetException(new HttpRequestException("access", null, System.Net.HttpStatusCode.Forbidden));
        await Assert.ThrowsAsync<HttpRequestException>(() => shared);
        Assert.False(vm.HasPreview);
        Assert.True(vm.HasError);
        Assert.True(f.Sessions.HasSession);
        Assert.Empty(f.Cache.Entries);
    }

    [Fact]
    public async Task Offline_copy_and_recovery_are_distinct_from_an_empty_catalog_and_a_network_failure()
    {
        using var f = await Fixture.CreateAsync(warm: false);
        var vm = f.ViewModel;
        f.Api.FetchCity = () => throw new HttpRequestException("offline");
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.True(vm.HasError);
        Assert.False(vm.HasNoMarkers);
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.True(vm.HasNoMarkers);
        Assert.False(vm.HasError);
        f.Api.FetchCity = () => throw new HttpRequestException("offline");
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.True(vm.HasStatus);
        Assert.True(vm.HasPreview);
        Assert.False(vm.HasError);
        f.Api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(Preview with { UnlockedCount = 1, Markers = [Free] });
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.False(vm.HasStatus);
        Assert.True(vm.HasMarkers);
    }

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

            Assert.False(vm.IsFreeFilter || vm.IsPassFilter);
            Assert.Equal([free, locked], vm.VisibleMarkers);
            vm.SelectMarker(locked);
            Assert.True(vm.IsLockedSelection);
            Assert.Null(vm.SelectedRecommendation);
            vm.SelectMarker(free);
            Assert.Equal("pin_free_selected", Style(free).ImageName);
            Assert.Equal(place, vm.SelectedRecommendation);
            vm.SelectNextMarkerCommand.Execute(null);
            Assert.Equal(free, vm.SelectedMarker);
            var preview = vm.Preview;
            vm.FilterCommand.Execute(FreeMapMarkerAccess.Locked);
            Assert.Same(preview, vm.Preview);
            Assert.False(vm.HasSelection);
            Assert.Equal(locked, Assert.Single(vm.VisibleMarkers));
            vm.SelectMarker(locked);
            Assert.Equal("pin_free", Style(free).ImageName);
            Assert.Equal("pin_pass_selected", Style(locked).ImageName);
            Assert.True(Style(locked).Priority > Style(free).Priority);
            Assert.True(vm.IsLockedSelection);
            Assert.Null(vm.SelectedRecommendation);
            vm.SelectPreviousMarkerCommand.Execute(null);
            Assert.Equal(locked, vm.SelectedMarker);
            vm.FilterCommand.Execute(FreeMapMarkerAccess.Unlocked);
            vm.SelectMarker(free);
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
        Assert.False(vm.HasSelection);
        Assert.True(vm.IsPassFilter);
        vm.SelectMarker(locked);
        Assert.Null(vm.SelectedRecommendation);
        Assert.Equal("pin_pass_selected", FreeMapPinStyle.For(vm.SelectedMarker!.Access, true).ImageName);
        vm.CloseSelectionCommand.Execute(null);
        vm.SelectMarker(marker);
        Assert.False(vm.HasSelection);
        Assert.Null(vm.SelectedRecommendation);
        vm.CloseSelectionCommand.Execute(null);
        Assert.True(vm.HasMarkers);
        Assert.False(vm.FilterCommand.CanExecute(FreeMapMarkerAccess.Unlocked));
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
                "original-token", Guid.NewGuid(), AccessMode: Shared.SessionAccessMode.FreeMapPreview,
                ExperienceMode: ExperienceMode.SelfServiceBuilder) };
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
            GoogleMapsLauncher.OpenRecommendation = null;
            BuilderSetupNavigation.OnOpen = null;
            BuilderSetupNavigation.OnClose = null;
            PaywallNavigation.OnOpen = null;
            SecureStorage.Default.BeforeGet = null;
            ViewModel.ResetForNewSession(); Sessions.Clear(); Shell.Current = PreviousShell;
        }
    }
}
