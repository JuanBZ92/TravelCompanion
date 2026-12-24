using System.Net;
using System.Net.Http.Json;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class DayRouteTests : IDisposable
{
    private readonly AuthSessionService _session = new();
    private readonly MobileBootstrapStore _store = new();
    private readonly AuthSessionDto _paid = new(Guid.NewGuid(), "route@example.invalid", "Test", false, "local",
        Guid.NewGuid(), AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder,
        Capabilities: new(true, true, true, false, false, true));
    private readonly DestinationSummaryDto _destination = new(Guid.NewGuid(), "Kyoto", "kyoto", "JP", "", "");
    private readonly Handler _handler = new();
    private readonly TravelCompanionApiClient _api;
    private readonly DayRouteService _service;
    private readonly TripScheduleDto _schedule;
    private readonly DayLeg _leg;
    private readonly HttpClient _client;
    private static readonly ItineraryRoutePointDto[] RiverDetour =
        [new(35, 135), new(35.02, 135), new(35.02, 135.04), new(35, 135.04)];

    public DayRouteTests()
    {
        _session.Clear();
        _client = new(_handler) { BaseAddress = new("https://map.example.invalid/") };
        _api = new() { _httpClient = _client };
        _service = new(_session, _api, _store, compatibleMap: true);
        var temple = MobileSyncFixture.Item("Temple", 9) with { Latitude = 35, Longitude = 135 };
        var museum = MobileSyncFixture.Item("Museum", 14) with { Latitude = 35, Longitude = 135.04m };
        _schedule = new(_paid.TripId!.Value, "Test", "Kyoto", temple.Date, temple.Date.AddDays(1), [temple, museum], 11);
        _leg = new(new(1, temple, false, true), new(2, museum, false, false));
        Catalog(Place("Stop", 35, 135.001m), Place("Street", 35.0201m, 135.02m));
    }

    public void Dispose()
    {
        _service.Clear();
        _session.Clear();
        _client.Dispose();
    }

    private RecommendationDto Place(string title, decimal lat, decimal lon) => new(Guid.NewGuid(), _destination.Id,
        title, "Cafe", "Kyoto", "", [], "", lat, lon, 20, null, null, ContentAccessLevel.Free, [], null);

    private void Catalog(params RecommendationDto[] places) =>
        _store.Value = new(DateTimeOffset.UtcNow, _destination,
            new(_paid.UserId, "", "", [], [], [], []), places, [], _schedule);

    private bool Select(string mode = "WALK", bool online = true, bool retry = false) =>
        _service.Select(_schedule, _schedule.StartsOn, _leg, mode, online, retry);

    private Task<DayNearbyResult?> NearbyAsync(CancellationToken ct = default) =>
        _service.LoadNearbyAsync(_schedule, _leg, null, false, ct);

    private sealed class Handler : HttpMessageHandler
    {
        public readonly List<(string Path, string? Bearer, ItineraryRouteRequest Body)> Requests = [];
        public Func<ItineraryRouteRequest, Task<HttpResponseMessage>> Reply { get; set; } =
            body => Task.FromResult(Available(body.Mode, RiverDetour));
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = await request.Content!.ReadFromJsonAsync<ItineraryRouteRequest>(ct);
            Requests.Add((request.RequestUri!.AbsolutePath, request.Headers.Authorization?.Parameter, body!));
            return await Reply(body!);
        }
    }

    private static HttpResponseMessage Available(string mode, ItineraryRoutePointDto[]? path) =>
        new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new ItineraryRouteDto(mode, "Available", "Temple", 45,
                OriginKind: "PreviousActivity") { Geometry = path })
        };

    [Fact]
    public async Task Paid_uses_the_bend_for_ranking_and_bounds_and_shares_one_request_with_the_sheet()
    {
        await _session.SaveAsync(_paid);
        var street = Place("Street", 35.0201m, 135.02m);
        Catalog(street, street, Place("Wrong side of river", 35, 135.02m), Place("Past the end", 34.994m, 135.04m));
        Assert.True(Select());
        var first = NearbyAsync();
        Assert.False(Select());
        var second = NearbyAsync();
        var result = Assert.IsType<DayNearbyResult>(await first);
        Assert.True(result.AlongRoute);
        Assert.True(_service.IsCurrent(result));
        Assert.Equal(result.Generation, (await second)!.Generation);
        var match = Assert.Single(result.Places);
        Assert.Equal(street, match.Place);
        Assert.InRange(Assert.IsType<double>(match.DistanceMeters), 10, 12);
        var bounds = _leg.Bounds((await _service.Geometry)!);
        Assert.Equal(35.02m, bounds.Max(m => m.Latitude));
        Assert.Equal(135.04m, bounds.Max(m => m.Longitude));
        Assert.False(Select(retry: true));
        var request = Assert.Single(_handler.Requests);
        Assert.Equal($"/api/mobile/itinerary/{_leg.Destination!.Item.Id}/route", request.Path);
        Assert.Equal("local", request.Bearer);
        Assert.Equal(new ItineraryRouteRequest("WALK")
        {
            IncludeGeometry = true, OriginKind = "PreviousActivity", PreviousActivityId = _leg.Origin!.Item.Id,
            ExpectedTripId = _schedule.TripId, ExpectedRevision = _schedule.Revision
        }, request.Body);
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(false, false, true, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, true, true, false)]
    public async Task Free_offline_denied_or_incompatible_uses_authorized_stop_catalog_only(
        bool free, bool online, bool compatible, bool routesAllowed)
    {
        await _session.SaveAsync(_paid with
        {
            AccessMode = free ? SessionAccessMode.FreeMapPreview : SessionAccessMode.Builder,
            Capabilities = _paid.Capabilities! with { CanCalculateRoutes = routesAllowed }
        });
        var stop = Place("Stop", 35.001m, 135);
        Catalog(stop, stop with { Id = Guid.NewGuid(), AccessLevel = ContentAccessLevel.Subscription },
            stop with { Id = Guid.NewGuid(), PackageIds = [Guid.NewGuid()] }, Place("Along path only", 35.02m, 135.02m));
        var service = new DayRouteService(_session, _api, _store, compatible);
        Assert.True(service.Select(_schedule, _schedule.StartsOn, _leg, "TRANSIT", online));
        var result = Assert.IsType<DayNearbyResult>(await service.LoadNearbyAsync(_schedule, _leg, null, false, default));
        Assert.False(result.AlongRoute);
        Assert.Equal(!online, result.Offline);
        Assert.Equal(stop, Assert.Single(result.Places).Place);
        Assert.Empty(_handler.Requests);
        service.Clear();
    }

    [Theory]
    [InlineData("quota")]
    [InlineData("unavailable")]
    [InlineData("bad-leg")]
    [InlineData("invalid")]
    [InlineData("no-path")]
    [InlineData("zero-length")]
    [InlineData("disabled")]
    public async Task Failed_provider_returns_stop_places_and_retries_only_on_explicit_request(string error)
    {
        await _session.SaveAsync(_paid);
        _handler.Reply = request => Task.FromResult(error switch
        {
            "quota" => new HttpResponseMessage(HttpStatusCode.TooManyRequests),
            "unavailable" => new HttpResponseMessage(HttpStatusCode.OK)
                { Content = JsonContent.Create(new ItineraryRouteDto(request.Mode, "Unavailable", "")) },
            "bad-leg" => Available("DRIVE", RiverDetour),
            "invalid" => Available(request.Mode, [new(93, 135), new(35, 135)]),
            "no-path" => Available(request.Mode, null),
            "zero-length" => Available(request.Mode, [new(35, 135), new(35, 135)]),
            _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        });
        Select();
        var result = Assert.IsType<DayNearbyResult>(await NearbyAsync());
        Assert.False(result.AlongRoute);
        Assert.Equal("Stop", Assert.Single(result.Places).Place.Title);
        Assert.False(Select());
        Assert.Single(_handler.Requests);
        _handler.Reply = request => Task.FromResult(Available(request.Mode, RiverDetour));
        Assert.True(Select(retry: true));
        Assert.True((await NearbyAsync())!.AlongRoute);
        Assert.False(_service.IsCurrent(result));
        Assert.Equal(2, _handler.Requests.Count);
    }

    [Fact]
    public async Task Repeated_visit_and_gap_use_adjacent_activities_without_bridging_missing_coordinates()
    {
        await _session.SaveAsync(_paid);
        var first = _leg.Origin!;
        var middle = _leg.Destination! with { Item = _leg.Destination.Item with { Latitude = null } };
        var back = new DayStop(3, first.Item with { Id = Guid.NewGuid(), StartsAt = new(17, 0) }, false, false);
        DayStop[] stops = [first, middle, back];
        var day = _schedule.StartsOn;
        var gap = new DayGap("afternoon", day.ToDateTime(new(15, 0)), day.ToDateTime(new(16, 0)));
        var gapLeg = DayLeg.Select(stops, first.Item.Id, gap, "Asia/Tokyo");
        Assert.Equal(new(middle, back), gapLeg);
        Assert.Equal(new(first, null), DayLeg.Select(stops, back.Item.Id, gap with
            { Start = day.ToDateTime(new(8, 0)), End = day.ToDateTime(new(9, 0)) }, "Asia/Tokyo"));
        Assert.Equal(new(first, middle), DayLeg.Select(stops, first.Item.Id, null, "Asia/Tokyo"));
        Assert.False(new DayLeg(first, back).CanDraw);
        Assert.False(gapLeg.CanDraw);
        _service.Select(_schedule, day, gapLeg, "WALK", true);
        var result = Assert.IsType<DayNearbyResult>(
            await _service.LoadNearbyAsync(_schedule, gapLeg, gap, false, default));
        Assert.Equal(gap, result.Gap);
        Assert.Equal(2, result.Places.Count);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task Period_search_keeps_repeat_visits_and_long_places_but_excludes_duplicates_external_and_locked()
    {
        await _session.SaveAsync(_paid);
        var shortVisit = Place("Short", 35, 135.001m) with { ProviderPlaceId = "id" };
        var planned = Place("Tomorrow", 35, 135.002m);
        var blocked = Place("Hidden", 35, 135.001m) with { AccessLevel = ContentAccessLevel.AdminOnly };
        var schedule = _schedule with
        {
            Items = [.. _schedule.Items, MobileSyncFixture.Item("Tomorrow", 14) with
                { Date = _schedule.EndsOn, RecommendationId = planned.Id, ProviderPlaceId = "scheduled" }]
        };
        Catalog(shortVisit, shortVisit with { Id = Guid.NewGuid(), Longitude = 135.003m },
            planned, blocked, planned with { Id = Guid.NewGuid(), ProviderPlaceId = "scheduled" },
            planned with { Id = Guid.NewGuid(), SuggestedDurationMinutes = 75 },
            planned with { Id = Guid.NewGuid(), Provider = "Google" });
        var day = _schedule.StartsOn;
        var gap = new DayGap("midday", day.ToDateTime(new(12, 0)), day.ToDateTime(new(13, 0)));
        _service.Select(schedule, day, _leg, "WALK", false);
        var choices = (await _service.LoadNearbyAsync(schedule, _leg, gap, false, default))!.Places;
        Assert.Equal(4, choices.Count);
        Assert.Equal(shortVisit, choices[0].Place);
        Assert.Contains(choices, row => row.Place == planned);
        Assert.Contains(choices, row => row.Place.ProviderPlaceId == "scheduled");
        Assert.Contains(choices, row => row.Place.SuggestedDurationMinutes == 75);
        _store.Value = _store.Value! with { Entitlements = _store.Value.Entitlements with { UserId = Guid.NewGuid() } };
        Assert.Empty((await NearbyAsync())!.Places);
    }

    [Theory]
    [InlineData("morning", 8, 12)]
    [InlineData("midday", 12, 15)]
    [InlineData("afternoon", 15, 20)]
    [InlineData("night", 20, 22)]
    public async Task Period_prioritizes_its_city_without_excluding_other_cities_or_requiring_coordinates(string period, int from, int to)
    {
        await _session.SaveAsync(_paid);
        var date = _schedule.EndsOn;
        var gap = new DayGap(period, date.ToDateTime(new(from, 0)), date.ToDateTime(new(to, 0)));
        var visit = Place("Museum", 35, 135) with { CitySlug = "kyoto", Neighborhood = "Gion", ProviderPlaceId = "museum" };
        var planned = Place("Already in itinerary", 35, 135);
        var schedule = _schedule with { Items = [_leg.Origin!.Item with { RecommendationId = planned.Id }] };
        Catalog(visit, visit with { Id = Guid.NewGuid() }, planned,
            Place("Other city", 35, 135) with { CitySlug = "tokyo" },
            Place("Too long", 35, 135) with { SuggestedDurationMinutes = (to - from) * 60 + 1 },
            Place("Locked", 35, 135) with { AccessLevel = ContentAccessLevel.Subscription },
            Place("Outside catalog", 35, 135) with { Provider = "Google" }, Place("No point", 0, 0));
        _service.Select(schedule, date, default, "WALK", true, city: "Kioto");
        var result = Assert.IsType<DayNearbyResult>(await _service.LoadNearbyAsync(schedule, default, gap, false, default));
        Assert.Equal(date, result.Date);
        Assert.Equal(gap, result.Gap);
        Assert.Equal("Kioto", result.City);
        Assert.False(result.AlongRoute);
        Assert.Equal([visit.Title, planned.Title, "Too long", "No point", "Other city"], result.Places.Select(e => e.Place.Title));
        Assert.All(result.Places, entry => Assert.Null(entry.DistanceMeters));
        Assert.Equal("Other city", Assert.Single(result.Search(ExploreFilter.All, "Other city")).Place.Title);
        Assert.Empty(_handler.Requests);
        Assert.True(_service.Select(schedule, date, default, "WALK", true, city: "Tokyo"));
        Assert.False(_service.IsCurrent(result));
    }

    [Fact]
    public async Task City_gap_returns_the_entire_eligible_list_and_filters_without_truncating_or_reordering()
    {
        await _session.SaveAsync(_paid);
        var date = _schedule.EndsOn;
        var gap = new DayGap("morning", date.ToDateTime(new(9, 38)), date.ToDateTime(new(12, 0)));
        var catalog = Enumerable.Range(0, 500).Select(i => Place($"Tokyo {i}", 35, 139 + i / 10000m) with
        {
            CitySlug = "tokyo",
            Category = (i % 5) switch { 3 => "Museum", 4 => "Other", _ => "Food" },
            Tags = i % 5 == 2 ? ["coffee"] : []
        }).ToArray();
        Catalog([.. catalog, catalog[1], catalog[2] with { Id = Guid.NewGuid(), SuggestedDurationMinutes = 143 },
            catalog[0] with { Id = Guid.NewGuid(), AccessLevel = ContentAccessLevel.AdminOnly },
            Place("Other city", 35, 135)]);
        _service.Select(_schedule, date, default, "WALK", true, city: "Tokio");
        var result = Assert.IsType<DayNearbyResult>(await _service.LoadNearbyAsync(_schedule, default, gap, false, default));
        var all = result.ForFilter(ExploreFilter.All);
        Assert.Equal(502, all.Count);
        Assert.Equal(catalog, all.Take(500).Select(entry => entry.Place));
        Assert.Equal(143, all[^2].Place.SuggestedDurationMinutes);
        Assert.Equal("Other city", all[^1].Place.Title);
        Assert.Equal(200, result.ForFilter(ExploreFilter.Food).Count);
        Assert.Equal(102, result.ForFilter(ExploreFilter.Tea).Count);
        Assert.Equal(100, result.ForFilter(ExploreFilter.Walk).Count);
        Assert.Same(all, result.ForFilter(ExploreFilter.All));
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task Free_stop_without_coordinates_uses_only_unlocked_places_in_the_selected_city()
    {
        await _session.SaveAsync(_paid with { AccessMode = SessionAccessMode.FreeMapPreview });
        var stop = _leg.Origin!;
        var leg = new DayLeg(stop with { Item = stop.Item with { Latitude = null } }, null);
        var visit = Place("Garden", 35, 135);
        Catalog(visit, visit with { Id = Guid.NewGuid(), AccessLevel = ContentAccessLevel.Subscription },
            visit with { Id = Guid.NewGuid(), PackageIds = [Guid.NewGuid()] },
            Place("Other city", 35, 135) with { CitySlug = "osaka" });
        _service.Select(_schedule, _schedule.StartsOn, leg, "WALK", true, city: "京都");
        var result = Assert.IsType<DayNearbyResult>(await _service.LoadNearbyAsync(_schedule, leg, null, false, default));
        var entry = Assert.Single(result.Places);
        Assert.Equal(visit, entry.Place);
        Assert.Null(entry.DistanceMeters);
        _service.Select(_schedule, _schedule.StartsOn, leg, "WALK", true, city: "");
        Assert.Empty((await _service.LoadNearbyAsync(_schedule, leg, null, false, default))!.Places);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task Map_without_stops_loads_a_missing_catalog_once_and_can_work_offline_with_cache()
    {
        await _session.SaveAsync(_paid);
        var cached = _store.Value;
        _store.Value = null;
        _store.Refresh = (_, _) => Task.FromResult(_store.Value = cached);
        var date = _schedule.EndsOn;
        _service.Select(_schedule, date, default, "WALK", true, city: "Kyoto");
        var result = await _service.LoadNearbyAsync(_schedule, default, null, false, default);
        Assert.Equal(2, result!.Places.Count);
        Assert.Equal(1, _store.RefreshRequests);
        _service.Select(_schedule, date, default, "WALK", false, city: "Kyoto");
        var offline = await _service.LoadNearbyAsync(_schedule, default, null, true, default);
        Assert.True(offline!.Offline);
        Assert.Equal(2, offline.Places.Count);
        Assert.Equal(1, _store.RefreshRequests);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task Losing_a_catalog_grant_invalidates_the_visible_paid_suggestion_immediately()
    {
        await _session.SaveAsync(_paid);
        Catalog(Place("Premium", 35, 135.002m) with { AccessLevel = ContentAccessLevel.Subscription });
        var level = ContentAccessLevel.Subscription;
        var empty = _store.Value!.Entitlements;
        _store.Value = _store.Value with
        {
            Entitlements = empty with
            {
                DestinationIds = [_destination.Id], AccessLevels = [level],
                Entitlements = [new(Guid.NewGuid(), level, _destination.Id, null, DateTimeOffset.UtcNow, null, "test")]
            }
        };
        Select(online: false);
        var paid = Assert.IsType<DayNearbyResult>(await NearbyAsync());
        Assert.Single(paid.Places);
        _store.Value = _store.Value with { Entitlements = empty };
        Assert.False(_service.IsCurrent(paid));
        Assert.Empty((await NearbyAsync())!.Places);
    }

    [Theory]
    [InlineData("mode")]
    [InlineData("day")]
    [InlineData("change")]
    [InlineData("offline")]
    [InlineData("revoke")]
    [InlineData("logout")]
    [InlineData("trip")]
    [InlineData("leave")]
    public async Task Late_answer_cannot_restore_an_old_line_or_suggestions(string change)
    {
        await _session.SaveAsync(_paid);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var complete = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.Reply = _ => { started.TrySetResult(); return complete.Task; };
        Select();
        var old = _service.Geometry;
        var nearby = NearbyAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        switch (change)
        {
            case "mode": Select("TRANSIT"); break;
            case "day": _service.Select(_schedule, _schedule.EndsOn, default, "WALK", true); break;
            case "change": _service.Select(_schedule with { Revision = 12 }, _schedule.StartsOn, _leg, "WALK", true); break;
            case "offline": Select(online: false); break;
            case "revoke": _session.ApplyCapabilities(_paid.Capabilities! with { CanCalculateRoutes = false }); break;
            case "logout": _session.Clear(); break;
            case "trip": await _session.SaveAsync(_paid with { TripId = Guid.NewGuid() }); break;
            case "leave": _service.Clear(); break;
        }
        complete.SetResult(Available("WALK", RiverDetour));
        Assert.Null(await old);
        Assert.Null(await nearby);
        if (change == "mode")
        {
            Assert.Null(await _service.Geometry);
            Assert.Equal(["WALK", "TRANSIT"], _handler.Requests.Select(r => r.Body.Mode));
        }
    }

    [Fact]
    public async Task Insertion_and_undo_discard_previous_route_and_ask_once_for_each_active_leg()
    {
        await _session.SaveAsync(_paid);
        Select();
        var first = Assert.IsType<DayNearbyResult>(await NearbyAsync());
        var added = new DayStop(2, MobileSyncFixture.Item("Added", 11) with { Latitude = 35.02m, Longitude = 135.02m }, false, false);
        var changed = _schedule with { Revision = 12, Items = [.. _schedule.Items, added.Item] };
        var leg = new DayLeg(_leg.Origin, added);
        _service.Select(changed, _schedule.StartsOn, leg, "WALK", true);
        Assert.False(_service.IsCurrent(first));
        await _service.Geometry;
        _service.Select(_schedule with { Revision = 13 }, _schedule.StartsOn, _leg, "WALK", true);
        await _service.Geometry;
        Assert.Equal([11, 12, 13], _handler.Requests.Select(r => r.Body.ExpectedRevision));
        Assert.Contains(added.Item.Id.ToString(), _handler.Requests[1].Path);
        Assert.Equal(_handler.Requests[0].Path, _handler.Requests[2].Path);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task Server_permission_loss_cannot_be_replaced_by_a_prior_sync(HttpStatusCode status)
    {
        await _session.SaveAsync(_paid);
        var version = _session.ContextVersion;
        var denials = _session.AccessDenials;
        var refreshes = 0;
        _session.SyncRequested += (_, _) => refreshes++;
        _handler.Reply = _ => Task.FromResult(new HttpResponseMessage(status));
        Select();
        Assert.Null(await _service.Geometry);
        Assert.False(_session.CanCalculateRoutes);
        Assert.Null(_session.TryApplySyncState(new(_paid.Capabilities!, DateTimeOffset.UtcNow.AddDays(1),
            _schedule.TripId, _destination.Id, "kyoto", 11, 1, 0, 0, 0), version, denials));
        Assert.Equal(status == HttpStatusCode.Forbidden, _session.HasKnownValidAccess);
        if (status == HttpStatusCode.Forbidden)
        {
            Assert.Equal(1, refreshes);
            Assert.True(_session.CanEditItinerary);
            Select();
            Assert.False((await NearbyAsync())!.AlongRoute);
            Assert.Single(_handler.Requests);
        }
    }
}
