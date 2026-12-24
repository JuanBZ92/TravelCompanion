using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class NearbyNavigationTests : IDisposable
{
    private readonly Shell _shell = Shell.Current;
    private readonly string _culture = LocalizationResourceManager.Instance.CurrentCulture.Name;
    private readonly Geolocation _location = Geolocation.Default;
    private readonly PermissionStatus _permission = Permissions.Status;
    private readonly int _requests = Permissions.Requests;
    private readonly Func<Uri, Task<bool>> _launcher = GoogleMapsLauncher.DayDirections;
    private readonly AuthSessionService _session = new();
    private readonly MobileBootstrapStore _bootstrap = new();
    private readonly Guid _trip = Guid.NewGuid();
    private readonly DateOnly _date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5));
    private readonly List<Uri> _launched = [];
    private static readonly TodayHotelBaseDto Hotel = new("Hotel & Spa", "East street", "hotel-id", 35.01m, 135.02m);
    private static readonly TravelerCapabilitiesDto Paid = new(true, true, true, false, false, true);
    private ScheduleItemDto _item = MobileSyncFixture.Item("Private booking", 16) with
    {
        City = "Kyoto", LocationName = "Temple", Address = "West street", Latitude = 35.11m,
        Longitude = 135.12m, ProviderPlaceId = "temple-id", TimeZoneId = "Asia/Tokyo"
    };
    private TripScheduleDto Schedule => new(_trip, "Test", "Japan", _date, _date.AddDays(6), [_item], 9)
        { TimeZoneId = "Asia/Tokyo" };
    private DayGap Gap => new("morning", _date.ToDateTime(new(9, 15)), _date.ToDateTime(new(11, 45)));

    private async Task<ScheduleViewModel> OpenAsync(SessionAccessMode mode = SessionAccessMode.Builder)
    {
        Shell.Current = new();
        Permissions.Status = PermissionStatus.Denied;
        Permissions.Requests = 0;
        Geolocation.Default = new();
        GoogleMapsLauncher.DayDirections = uri => { _launched.Add(uri); return Task.FromResult(true); };
        await _session.SaveAsync(new(Guid.NewGuid(), "test@example.invalid", "Test", false, "local", _trip,
            AccessMode: mode, ExperienceMode: ExperienceMode.SelfServiceBuilder,
            Capabilities: mode == SessionAccessMode.Builder ? Paid : new(false, false, true, false, false)));
        if (mode == SessionAccessMode.Builder)
            _session.ApplySyncState(new(Paid, DateTimeOffset.UtcNow.AddMinutes(30),
                _trip, null, null, 1, 9, 1, 1, 1, Features: new(Assistant: true)));
        _item = _item with { Date = _date };
        var sync = new MobileSyncStateStore();
        var api = new TravelCompanionApiClient();
        var cache = new OfflineCacheService();
        var documents = new TripDocumentStore(cache, _session, api, new ReservationDocumentLinkStore(cache, _session));
        var offline = new OfflineTripPreparationService(_session, _bootstrap, api, cache, documents, new(), sync);
        var vm = new ScheduleViewModel(_session, offline, _bootstrap, sync);
        vm.SetOverviewForTest(Schedule, _date, _date);
        vm.SetDirectionsForTest(_date, Hotel, new DayStop(1, _item, false, true));
        return vm;
    }

    [Fact]
    public async Task Camera_never_retains_previous_hotel_or_locked_day_after_date_or_access_changes()
    {
        var vm = await OpenAsync();
        Assert.Equal(Hotel.Latitude, Assert.Single(vm.MapFallback()).Latitude);
        await vm.SelectInitialDateAsync(_date.AddDays(1));
        Assert.Empty(vm.MapFallback());
        vm.SetDirectionsForTest(_date.AddDays(1), null);
        Assert.All(vm.MapFallback(), marker => Assert.NotEqual(Hotel.Latitude, marker.Latitude));
        vm.SelectedDayFilter = new(_date.AddDays(1), 2, "Osaka", isLocked: true);
        Assert.Empty(vm.MapFallback());
        vm.SetDirectionsForTest(_date.AddDays(1), Hotel);
        _session.Clear();
        Assert.Empty(vm.MapFallback());
    }

    [Fact]
    public async Task A_visit_crossing_from_midday_into_afternoon_keeps_the_afternoon_add_action_active()
    {
        var vm = await OpenAsync();
        _item = _item with { StartsAt = new(14, 30), EndsAt = new(16, 0), EndsOn = _date };
        var rows = DayAgenda.Build(Schedule, _date, DateTimeOffset.UtcNow);
        var timeline = DayAgenda.Timeline(rows, true, DateTime.UtcNow);
        var add = Assert.Single(timeline, row => row.AddPeriod == "afternoon");
        var period = DayAgenda.OccupiedPeriod(_date, add.AddPeriod!);
        var remaining = Assert.Single(DayAgenda.Intervals(rows, "afternoon"));
        Assert.True(remaining.HasPlans);
        Assert.Equal("16:00 – 20:00", remaining.Range);
        Assert.True(ScheduleViewModel.ContainsPeriod(rows, period));
        var selection = Assert.IsType<DayNearbySelection>(vm.NearbySelection(period));
        Assert.Equal(selection, vm.ResolveNearbySelection(selection, rows));
        Assert.False(ScheduleViewModel.ContainsPeriod(rows, DayAgenda.OccupiedPeriod(_date.AddDays(1), "afternoon")));
        Assert.False(ScheduleViewModel.ContainsPeriod(rows, DayAgenda.OccupiedPeriod(_date, "night")));
    }

    [Fact]
    public async Task Filled_period_opens_search_without_needing_a_free_interval_or_a_previous_stop()
    {
        var vm = await OpenAsync();
        var gap = new DayGap("afternoon", _date.ToDateTime(new(15, 0)), _date.ToDateTime(new(20, 0))) { HasPlans = true };
        var selection = Assert.IsType<DayNearbySelection>(vm.NearbySelection(gap));
        AgendaRow row = new(new DayStop(1, _item, false, false), null, gap.Start);
        Assert.Equal(selection, vm.ResolveNearbySelection(selection, [row]));
        Assert.Null(vm.ResolveNearbySelection(selection, []));
        Assert.False(ScheduleViewModel.ContainsPeriod([row], gap with { Period = "morning" }));
    }

    public void Dispose()
    {
        _session.Clear();
        Shell.Current = _shell;
        Geolocation.Default = _location;
        Permissions.Status = _permission;
        Permissions.Requests = _requests;
        GoogleMapsLauncher.DayDirections = _launcher;
        LocalizationResourceManager.Instance.SetCulture(_culture);
    }

    [Theory]
    [InlineData(SessionAccessMode.Builder, true)]
    [InlineData(SessionAccessMode.Builder, false)]
    [InlineData(SessionAccessMode.FreeMapPreview, true)]
    [InlineData(SessionAccessMode.FreeMapPreview, false)]
    public async Task Directions_keep_the_day_and_delegate_origin_without_waiting_for_GPS(SessionAccessMode mode, bool gps)
    {
        var vm = await OpenAsync(mode);
        Permissions.Status = gps ? PermissionStatus.Granted : PermissionStatus.Denied;
        Assert.True(vm.CanOpenStayMap);
        await vm.DirectionsCommand.ExecuteAsync(_item);
        await vm.OpenStayMapCommand.ExecuteAsync(null);
        Assert.Equal(2, _launched.Count);
        Assert.Contains("destination=35.11%2C135.12&destination_place_id=temple-id", _launched[0].AbsoluteUri);
        Assert.Contains("destination=Hotel%20%26%20Spa&destination_place_id=hotel-id", _launched[1].AbsoluteUri);
        foreach (var uri in _launched)
        {
            Assert.StartsWith("https://www.google.com/maps/dir/?api=1", uri.AbsoluteUri);
            Assert.DoesNotContain("origin=", uri.AbsoluteUri);
            Assert.DoesNotContain("Private", uri.AbsoluteUri);
            Assert.DoesNotContain("travelmode=", uri.AbsoluteUri);
        }
        Assert.Equal(0, Permissions.Requests);
        Assert.Equal(0, Geolocation.Default.Reads);
        Assert.Equal(_date, vm.SelectedDateForTest);
        Assert.Equal(_item.Id, vm.ActiveStopId);
        Assert.Empty(Shell.Current.Navigations);
        Assert.Empty(Shell.Current.Navigation.Modals);
    }

    [Fact]
    public async Task Internal_stay_resolves_an_authorized_catalog_reference_and_never_opens_a_dropped_pin()
    {
        var vm = await OpenAsync();
        var place = new RecommendationDto(Guid.NewGuid(), Guid.NewGuid(), Hotel.Name, "Hotel", "Kyoto",
            "", [], "", 35, 135, 60, null, null, ContentAccessLevel.Free, [], null) { ProviderPlaceId = "ChIJ_123" };
        vm.AddPlaceForTest(place);
        vm.SetDirectionsForTest(_date, Hotel with { ProviderPlaceId = $"yuku:{place.Id:N}" });
        await vm.OpenStayMapCommand.ExecuteAsync(null);
        Assert.Equal("https://www.google.com/maps/dir/?api=1&destination=Hotel%20%26%20Spa&destination_place_id=ChIJ_123",
            Assert.Single(_launched).AbsoluteUri);
    }

    [Theory]
    [InlineData("yuku:dfb28853709c4982b87bb2d294410ca9")]
    [InlineData("yuku:bad")]
    [InlineData("other:private")]
    [InlineData(null)]
    public void Missing_or_internal_hotel_reference_uses_name_and_address_instead_of_position(string? id)
    {
        var uri = RouteDirectionsUri.ForHotel(Hotel with { ProviderPlaceId = id }, null);
        Assert.Equal("https://www.google.com/maps/dir/?api=1&destination=Hotel%20%26%20Spa%2C%20East%20street",
            uri.AbsoluteUri);
    }

    [Theory]
    [InlineData("yuku:dfb28853709c4982b87bb2d294410ca9", false)]
    [InlineData("dfb28853709c4982b87bb2d294410ca9", false)]
    [InlineData("other:private", false)]
    [InlineData("ChIJ_123", true)]
    public void Map_search_and_place_directions_share_the_external_reference_filter(string providerId, bool external)
    {
        var place = new RecommendationDto(Guid.NewGuid(), Guid.NewGuid(), Hotel.Name, "Hotel", "Kyoto",
            "", [], "", 35, 135, 60, null, null, ContentAccessLevel.Free, [], null) { ProviderPlaceId = providerId };
        var search = RouteDirectionsUri.ForSearch(Hotel.Name, providerId).AbsoluteUri;
        var route = RouteDirectionsUri.ForRecommendation(place).AbsoluteUri;
        Assert.Equal("https://www.google.com/maps/search/?api=1&query=Hotel%20%26%20Spa"
            + (external ? "&query_place_id=ChIJ_123" : ""), search);
        Assert.Equal("https://www.google.com/maps/dir/?api=1&destination=35%2C135"
            + (external ? "&destination_place_id=ChIJ_123" : ""), route);
    }

    [Fact]
    public async Task Returning_from_detail_keeps_the_day_gap_and_filter_as_the_clock_advances()
    {
        var vm = await OpenAsync();
        var morning = Assert.IsType<DayNearbySelection>(vm.NearbySelection(Gap)) with
        {
            Filter = ExploreFilter.Food, FirstVisiblePlace = Guid.NewGuid(), Query = "sushi"
        };
        var later = Gap with { Start = Gap.Start.AddMinutes(2) };
        var other = Gap with { Start = Gap.End, End = Gap.End.AddHours(1) };
        AgendaRow[] agenda = [new(null, other, other.Start), new(null, later, later.Start)];
        var restored = vm.ResolveNearbySelection(morning, agenda);
        Assert.Equal(morning with { Gap = later }, restored);
        Assert.Null(vm.ResolveNearbySelection(morning, [agenda[0]]));
        Assert.Null(vm.ResolveNearbySelection(morning, []));
        var city = Assert.IsType<DayNearbySelection>(vm.NearbySelection()) with { Filter = ExploreFilter.Tea };
        Assert.Equal(city, vm.ResolveNearbySelection(city, []));
        Assert.Null(vm.NearbySelection(Gap with { Start = Gap.Start.AddDays(1) }));
    }

    [Theory]
    [InlineData("logout")]
    [InlineData("day")]
    [InlineData("city")]
    [InlineData("trip")]
    [InlineData("revision")]
    [InlineData("expired")]
    [InlineData("locked")]
    [InlineData("session")]
    public async Task Back_does_not_restore_recommendations_for_a_stale_day_or_session(string change)
    {
        var vm = await OpenAsync();
        var selection = Assert.IsType<DayNearbySelection>(vm.NearbySelection(Gap));
        AgendaRow[] agenda = [new(null, Gap, Gap.Start)];
        Assert.Equal(selection, vm.ResolveNearbySelection(selection, agenda));
        switch (change)
        {
            case "logout": _session.Clear(); break;
            case "day": await vm.SelectInitialDateAsync(_date.AddDays(1)); break;
            case "city": vm.SelectedDayFilter = new(_date, 1, "Osaka"); break;
            case "trip": vm.SetOverviewForTest(Schedule with { TripId = Guid.NewGuid() }, _date, _date); break;
            case "revision": vm.SetOverviewForTest(Schedule with { Revision = 10 }, _date, _date); break;
            case "expired": Expire(); break;
            case "locked": vm.SelectedDayFilter = new(_date, 1, "Kyoto", isLocked: true); break;
            case "session":
                var user = _session.CurrentUserId!.Value;
                _session.Clear();
                await _session.SaveAsync(new(user, "test@example.invalid", "Test", false, "local", _trip,
                    AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder,
                    Capabilities: Paid));
                Assert.NotNull(vm.NearbySelection(Gap));
                break;
        }
        Assert.Null(vm.ResolveNearbySelection(selection, agenda));
    }

    [Fact]
    public async Task Invalid_coordinates_and_disabled_GPS_use_real_address_without_leaking_booking_details()
    {
        _item = _item with { Latitude = 0, Longitude = 0, Address = "12 & 14", LocationName = "" };
        var vm = await OpenAsync();
        Permissions.Status = PermissionStatus.Granted;
        Geolocation.Default.Disabled = true;
        vm.SetDirectionsForTest(_date, Hotel with { Latitude = 95, ProviderPlaceId = null }, new DayStop(1, _item, false, true));
        await vm.OpenStayMapCommand.ExecuteAsync(null);
        await vm.DirectionsCommand.ExecuteAsync(_item);
        Assert.Contains("destination=Hotel%20%26%20Spa%2C%20East%20street", _launched[0].AbsoluteUri);
        Assert.Contains("destination=12%20%26%2014%2C%20Kyoto", _launched[1].AbsoluteUri);
        Assert.DoesNotContain("Private", _launched[1].AbsoluteUri);
        Assert.All(_launched, uri => Assert.DoesNotContain("origin=", uri.AbsoluteUri));
        Assert.DoesNotContain("origin=", RouteDirectionsUri.ForStop(_item, new(0, 0)).AbsoluteUri);
    }

    [Fact]
    public async Task Missing_destinations_invisible_stops_and_locked_days_cannot_launch()
    {
        var vm = await OpenAsync();
        var missing = _item with { Latitude = null, Address = "", LocationName = "" };
        vm.SetDirectionsForTest(_date, new("", "", null, 0, 0), new DayStop(1, missing, false, true));
        Assert.False(vm.CanOpenStayMap);
        await vm.OpenStayMapCommand.ExecuteAsync(null);
        await vm.DirectionsCommand.ExecuteAsync(missing);
        await vm.DirectionsCommand.ExecuteAsync(_item);
        vm.SetDirectionsForTest(_date, Hotel, new DayStop(1, _item, false, true));
        vm.SelectedDayFilter = new(_date, 1, "Kyoto", isLocked: true);
        await vm.OpenStayMapCommand.ExecuteAsync(null);
        await vm.DirectionsCommand.ExecuteAsync(_item);
        await vm.OpenNearbyAssistantAsync(Gap);
        Assert.Empty(Shell.Current.Navigations);
        Assert.Empty(_launched);
    }

    [Theory]
    [InlineData("logout")]
    [InlineData("trip")]
    [InlineData("stop")]
    [InlineData("day")]
    [InlineData("hotel")]
    [InlineData("cancel")]
    [InlineData("expired")]
    public async Task Late_handoff_failure_is_discarded_after_context_changes(string change)
    {
        var vm = await OpenAsync();
        Permissions.Status = PermissionStatus.Granted;
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        GoogleMapsLauncher.DayDirections = _ => pending.Task;
        var launch = change == "hotel" ? vm.OpenStayMapCommand.ExecuteAsync(null) : vm.DirectionsCommand.ExecuteAsync(_item);
        Assert.False(launch.IsCompleted);
        switch (change)
        {
            case "logout": _session.Clear(); break;
            case "trip": vm.SetOverviewForTest(Schedule with { TripId = Guid.NewGuid() }, _date, _date); break;
            case "stop": vm.ActiveStopId = Guid.NewGuid(); break;
            case "day": await vm.SelectInitialDateAsync(_date.AddDays(1)); break;
            case "hotel": vm.SetDirectionsForTest(_date, Hotel with { Name = "Other" }); break;
            case "cancel": vm.DirectionsCommand.Cancel(); break;
            case "expired": Expire(); break;
        }
        pending.SetResult(false);
        await launch;
        Assert.Empty(_launched);
        Assert.False(vm.HasError);
    }

    [Fact]
    public async Task Maps_failure_can_be_retried_and_a_late_failure_does_not_pollute_another_session()
    {
        var vm = await OpenAsync();
        GoogleMapsLauncher.DayDirections = _ => throw new InvalidOperationException();
        await vm.OpenStayMapCommand.ExecuteAsync(null);
        Assert.Equal(LocalizationResourceManager.Instance["RevAgendaNoMap"], vm.ErrorMessage);
        GoogleMapsLauncher.DayDirections = _ => Task.FromResult(true);
        await vm.OpenStayMapCommand.ExecuteAsync(null);
        Assert.False(vm.HasError);
        GoogleMapsLauncher.DayDirections = _ => { _session.Clear(); return Task.FromResult(false); };
        await vm.DirectionsCommand.ExecuteAsync(_item);
        Assert.False(vm.HasError);
    }

    [Fact]
    public async Task Disabled_assistant_blocks_the_route_even_if_the_pass_allows_chat()
    {
        var vm = await OpenAsync();
        Assert.True(vm.ShowAssistant);
        _session.ApplySyncState(new(Paid, DateTimeOffset.UtcNow.AddMinutes(30),
            _trip, null, null, 1, 9, 1, 1, 1, Features: new(Assistant: false)));
        Assert.False(vm.ShowAssistant);
        await vm.OpenNearbyAssistantAsync(Gap);
        Assert.Empty(Shell.Current.Navigations);
    }

    private void Expire() => _session.ApplySyncState(new(Paid, DateTimeOffset.UtcNow.AddMinutes(-1),
        _trip, null, null, 1, 9, 1, 1, 1));

    private async Task<NearbyAssistantRoute> RouteAsync(ScheduleViewModel vm, DayGap? gap)
    {
        await vm.OpenNearbyAssistantAsync(gap);
        var navigation = Assert.Single(Shell.Current.Navigations);
        Assert.Equal("assistant", navigation.Route);
        Assert.False(navigation.Parameters.ContainsKey("FreeTimeDate"));
        return Assert.IsType<NearbyAssistantRoute>(navigation.Parameters["NearbyRoute"]);
    }

    [Theory]
    [InlineData("es", true)]
    [InlineData("en-US", true)]
    [InlineData("es", false)]
    [InlineData("en-US", false)]
    public async Task Assistant_opens_editable_day_or_gap_with_no_automatic_submission(string culture, bool gap)
    {
        LocalizationResourceManager.Instance.SetCulture(culture);
        var vm = await OpenAsync();
        var route = await RouteAsync(vm, gap ? Gap : null);
        var chat = new TravelChatViewModel(_session, _bootstrap) { MessageText = "Prior draft" };
        chat.LoadNearbySchedule(Schedule);
        chat.OpenNearbyConversation(route);
        Assert.True(chat.ShowAssistantConversation);
        Assert.False(chat.IsFreeTimeSearch);
        Assert.Equal(_date, DateOnly.FromDateTime(chat.PlanningDate));
        Assert.True(chat.DateSelectedByTraveler);
        Assert.Equal("Kyoto", chat.City);
        Assert.Contains("Kyoto", chat.MessageText);
        Assert.Contains(culture == "es" ? "¿Qué" : "What", chat.MessageText);
        Assert.Equal(gap, chat.MessageText.Contains("09:15 – 11:45"));
        Assert.Empty(chat.Messages);
        Assert.Null(chat.PendingRetryRequest);
        Assert.Equal(0, chat.Location.Requests);
        Assert.True(chat.CanSubmitNearby());
        chat.ReleaseNearbyDraft();
        Assert.Equal("Prior draft", chat.MessageText);
    }

    [Fact]
    public async Task Context_is_validated_when_opening_and_before_sending_a_draft()
    {
        var vm = await OpenAsync();
        var route = await RouteAsync(vm, Gap);
        var chat = new TravelChatViewModel(_session, _bootstrap);
        chat.LoadNearbySchedule(Schedule with { Revision = 10 });
        chat.OpenNearbyConversation(route);
        Assert.False(chat.ShowAssistantConversation);
        Assert.Empty(chat.MessageText);
        Assert.True(chat.HasError);
        chat.LoadNearbySchedule(Schedule);
        chat.OpenNearbyConversation(route);
        Assert.True(chat.CanSubmitNearby());
        Expire();
        Assert.False(chat.CanSubmitNearby());
        Assert.False(vm.CanOpenStayMap);
        await vm.OpenNearbyAssistantAsync(Gap);
        Assert.Single(Shell.Current.Navigations);
    }

    [Fact]
    public async Task Route_rejects_replaced_session_trip_changed_schedule_wrong_day_or_overlapping_bookings()
    {
        var vm = await OpenAsync();
        var route = await RouteAsync(vm, Gap);
        var now = DateTimeOffset.UtcNow;
        Assert.Null(route.Resolve(_session, Schedule with { TripId = Guid.NewGuid() }, now));
        Assert.Null(route.Resolve(_session, Schedule with { Revision = 10 }, now));
        Assert.Null((route with { Date = _date.AddDays(1) }).Resolve(_session, Schedule, now));
        Assert.Null((route with { UserId = Guid.NewGuid() }).Resolve(_session, Schedule, now));
        Assert.Null((route with { Version = route.Version - 1 }).Resolve(_session, Schedule, now));
        Assert.Null(route.Resolve(_session, Schedule with { Items = [_item with { StartsAt = new(10, 0) }] }, now));
        var local = new DateTimeOffset(_date.ToDateTime(new(10, 5)), TimeSpan.FromHours(9));
        Assert.Equal(_date.ToDateTime(new(10, 5)), route.Resolve(_session, Schedule, local)?.Gap?.Start);
        Assert.Null(route.Resolve(_session, Schedule, local.AddHours(2)));
        _session.Clear();
        Assert.Null(route.Resolve(_session, Schedule, now));
    }

    [Fact]
    public async Task Read_only_and_an_invalid_gap_do_not_open_the_assistant()
    {
        var vm = await OpenAsync();
        await vm.OpenNearbyAssistantAsync(Gap with { End = Gap.Start });
        Assert.True(vm.HasError);
        vm = await OpenAsync(SessionAccessMode.BuilderReadOnly);
        await vm.OpenNearbyAssistantAsync(null);
        Assert.Empty(Shell.Current.Navigations);
    }
}
