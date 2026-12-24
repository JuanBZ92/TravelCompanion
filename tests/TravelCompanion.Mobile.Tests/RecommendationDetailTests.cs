using System.Net;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class RecommendationDetailTests : IDisposable
{
    private static readonly byte[] Red = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAAD0lEQVR4AQEEAPv/AP8AAAMBAQCNHeWCAAAAAElFTkSuQmCC");
    private static readonly byte[] Blue = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAEElEQVR4AQEFAPr/AAAA//UC+AH1tLbOlQAAAABJRU5ErkJggg==");
    private readonly AuthSessionService _session = new();
    private readonly TravelCompanionApiClient _api = new();
    private readonly PhotoHandler _photos = new();
    private readonly HttpClient _client;
    private readonly FreeMapStore _free;
    private readonly RecommendationDetailViewModel _vm;
    private readonly AuthSessionDto _account = new(Guid.NewGuid(), "detail@example.invalid", "Test", false, "local", Guid.NewGuid());
    private readonly RecommendationDto _place = new(Guid.NewGuid(), Guid.NewGuid(), "Museum", "Culture",
        "Kyoto", "Note", [], "low", 35, 135, 45, null, null, ContentAccessLevel.Free, [], null);
    private readonly string _originalLanguage = LocalizationResourceManager.Instance.CurrentCulture.Name;
    private readonly Func<RecommendationDto, Task<bool>> _directions = GoogleMapsLauncher.Directions;
    private int _details;
    private RecommendationDto _detail;

    public RecommendationDetailTests()
    {
        Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
        _detail = _place with { PhotoVersion = Guid.NewGuid() };
        _api.PlaceDetail = (_, _) =>
        {
            _details++;
            return Task.FromResult(ApiCallResult<RecommendationDto>.Success(_detail));
        };
        _client = new(_photos) { BaseAddress = new("https://synthetic.invalid/") };
        _free = new(_api, new(), new(), _session);
        _vm = new(new(_session, _api), _api, _session, new(), _free, _client);
    }

    public void Dispose()
    {
        _vm.Pause();
        _session.Clear();
        _client.Dispose();
        Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
        GoogleMapsLauncher.Directions = _directions;
        LocalizationResourceManager.Instance.SetCulture(_originalLanguage);
    }

    private void Open(RecommendationDto? place = null, FreeMapMarkerDto? marker = null, bool unlocked = true)
    {
        var query = new Dictionary<string, object> { ["Recommendation"] = place ?? _place, ["IsUnlocked"] = unlocked };
        if (marker is not null) { query["FreeMarker"] = marker; query["FreeCity"] = "kyoto"; }
        _vm.ApplyQueryAttributes(query);
    }

    [Fact]
    public async Task Opening_from_the_day_map_carries_the_gap_only_for_this_visit()
    {
        await _session.SaveAsync(_account);
        var day = new DateOnly(2026, 12, 25);
        var gap = new DayGap("morning", day.ToDateTime(new(8, 0)), day.ToDateTime(new(12, 0)));
        _vm.ApplyQueryAttributes(new Dictionary<string, object>
        {
            ["Recommendation"] = _place, ["VisitDate"] = day, ["VisitGap"] = gap
        });
        Assert.Equal(day, _vm.VisitDate);
        Assert.Equal(gap, _vm.VisitGap);
        Open();
        Assert.Null(_vm.VisitDate);
        Assert.Null(_vm.VisitGap);
    }

    private async Task<FreeMapMarkerDto> OpenFreeCityAsync()
    {
        await _session.SaveAsync(_account with { TripId = null, AccessMode = SessionAccessMode.FreeMapPreview });
        var marker = new FreeMapMarkerDto("first", 35, 135, FreeMapMarkerAccess.Unlocked, _place);
        var markers = Enumerable.Range(1, 500)
            .Select(i => new FreeMapMarkerDto($"hidden-{i}", 35, 135, FreeMapMarkerAccess.Locked, null)).Prepend(marker).ToArray();
        _api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(new(DateTimeOffset.UtcNow,
            new("kyoto", "Kyoto", 35, 135, 0, 0), null, 1, 500, markers));
        await _free.RefreshCityAsync("local", "kyoto");
        return marker;
    }

    [Fact]
    public async Task Free_map_never_downloads_per_marker_and_only_authorized_detail_supplies_the_version()
    {
        var marker = await OpenFreeCityAsync();
        Assert.Empty(_photos.Calls);
        Assert.Equal(0, _details);
        Open(_place with { PhotoVersion = Guid.NewGuid() }, marker);
        Assert.Equal(1, _details);
        Assert.Equal(Red, _vm.Photo);
        var request = Assert.Single(_photos.Calls);
        Assert.Equal($"https://synthetic.invalid/api/mobile/recommendations/{_place.Id}/photo/{_detail.PhotoVersion}", request.Url);
        Assert.Equal("Bearer local", request.Authorization);
        Assert.True(request.NoStore);
        await _free.ClearAsync();
        _vm.CheckAccess();
        Assert.True(_vm.ShowBlocked);
        Assert.Null(_vm.Photo);
    }

    [Theory]
    [InlineData("blocked")]
    [InlineData("locked")]
    [InlineData("forged")]
    [InlineData("private")]
    [InlineData("other-id")]
    public async Task Blocked_or_mismatched_Free_markers_never_open_private_details(string reason)
    {
        var marker = await OpenFreeCityAsync();
        var place = _place;
        if (reason == "locked") marker = marker with { Access = FreeMapMarkerAccess.Locked };
        if (reason == "forged") marker = marker with { MarkerKey = "hidden-1" };
        if (reason == "private") place = place with { PackageIds = [Guid.NewGuid()] };
        if (reason == "other-id") place = place with { Id = Guid.NewGuid() };
        Open(place, marker, reason != "blocked");
        Assert.True(_vm.ShowBlocked);
        Assert.Null(_vm.Recommendation);
        Assert.Empty(_photos.Calls);
        Assert.Equal(0, _details);
    }

    [Fact]
    public async Task Only_a_new_snapshot_of_the_selected_city_can_withdraw_its_marker()
    {
        var marker = await OpenFreeCityAsync();
        Open(_place, marker);
        Assert.Equal(Red, _vm.Photo);
        var city = _free.CurrentPreview!;
        _api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(city with
        {
            City = city.City with { Slug = "osaka" },
            Markers = []
        });
        await _free.RefreshCityAsync("local", "osaka");
        _vm.CheckAccess();
        Assert.True(_vm.IsUnlocked);
        Assert.Equal(Red, _vm.Photo);
        _api.FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(city with
        {
            Markers = [marker with { Access = FreeMapMarkerAccess.Locked, Recommendation = null }]
        });
        await _free.RefreshCityAsync("local", "kyoto");
        _vm.CheckAccess();
        Assert.True(_vm.ShowBlocked);
        Assert.Null(_vm.Photo);
        Assert.Single(_photos.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task An_authoritative_detail_denial_invalidates_the_older_offline_preview(HttpStatusCode status)
    {
        var marker = await OpenFreeCityAsync();
        _api.PlaceDetail = (_, _) => Task.FromResult(ApiCallResult<RecommendationDto>.FromStatusCode(status));
        Open(_place, marker);
        Assert.True(_vm.ShowBlocked);
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        Open(_place, marker);
        Assert.True(_vm.ShowBlocked);
        Assert.Null(_vm.Recommendation);
        Assert.Empty(_photos.Calls);
    }

    [Theory]
    [InlineData(FreeAccessPolicy.PersistentFree, true)]
    [InlineData(FreeAccessPolicy.TimedTrial, false)]
    public async Task A_timed_draft_expires_while_the_place_is_open_but_persistent_Free_has_no_draft_timeout(
        FreeAccessPolicy policy, bool allowed)
    {
        var marker = await OpenFreeCityAsync();
        var deadline = DateTimeOffset.UtcNow.AddMinutes(2);
        _session.ApplyTrialAccess(new(true, TrialAccessState.Editing, deadline, deadline, 1, 0, "USD", null)
            { FreePolicy = policy });
        Open(_place, marker);
        Assert.Equal(Red, _vm.Photo);
        _vm.CheckAccess(deadline.AddSeconds(1));
        Assert.Equal(allowed, _vm.IsUnlocked);
        Assert.Equal(allowed, _vm.Photo is not null);
    }

    [Fact]
    public async Task Offline_Free_uses_the_verified_city_not_navigation_content_and_preserves_actions()
    {
        var marker = await OpenFreeCityAsync();
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        Open(_place with { Title = "wrong", PhotoVersion = Guid.NewGuid() }, marker);
        Assert.Equal(_place.Title, _vm.Recommendation!.Title);
        Assert.True(_vm.DetailUnavailable);
        Assert.Null(_vm.Photo);
        Assert.Empty(_photos.Calls);
        _api.SaveFavorite = (_, _, _) => Task.FromResult(ApiCallStatus.TransientFailure);
        await _vm.ToggleFavoriteCommand.ExecuteAsync(null);
        Assert.True(_vm.IsFavorite);
        GoogleMapsLauncher.Directions = place => Task.FromResult(place.Id != _place.Id);
        await _vm.OpenMapsCommand.ExecuteAsync(null);
        Assert.True(_vm.HasError);
        Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
        await _vm.RetryDetailCommand.ExecuteAsync(null);
        Assert.False(_vm.DetailUnavailable);
        Assert.Equal(Red, _vm.Photo);
        _vm.Pause();
        Assert.Null(_vm.Photo);
        _vm.Resume();
        Assert.Equal(Red, _vm.Photo);
        Assert.True(_vm.IsFavorite);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("malformed")]
    [InlineData("unavailable")]
    [InlineData("withdrawn")]
    [InlineData("wrong-type")]
    [InlineData("oversized")]
    [InlineData("external")]
    public async Task Absent_or_failed_photo_keeps_location_and_the_editorial_details(string reason)
    {
        await _session.SaveAsync(_account);
        if (reason == "missing") _detail = _detail with { PhotoVersion = null };
        if (reason == "external") _detail = _detail with { Provider = "Google" };
        _photos.Response = () => Task.FromResult(reason switch
        {
            "malformed" => Png([1, 2, 3]),
            "unavailable" => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            "withdrawn" => new HttpResponseMessage(HttpStatusCode.NotFound),
            "wrong-type" => Png(Red, "text/html"),
            "oversized" => Png(new byte[4 * 1024 * 1024 + 1]),
            _ => Png(Red)
        });
        Open();
        Assert.Equal(reason is "missing" or "external" ? 0 : 1, _photos.Calls.Count);
        Assert.Null(_vm.Photo);
        Assert.Equal(_place.Neighborhood, _vm.Recommendation!.Neighborhood);
        Assert.True(_vm.IsUnlocked);
        Assert.False(_vm.DetailUnavailable);
    }

    [Fact]
    public async Task Photo_revision_reloads_only_the_open_place_and_a_withdrawal_clears_the_previous_image()
    {
        await _session.SaveAsync(_account);
        Open();
        Assert.Equal(Red, _vm.Photo);
        var state = new MobileSyncStateDto(new(true, true, false, false, false), DateTimeOffset.UtcNow.AddDays(1),
            _account.TripId, null, null, 1, 1, 1, 1, 1, PlacePhotoVersion: 1);
        _detail = _detail with { PhotoVersion = Guid.NewGuid() };
        _photos.Response = () => Task.FromResult(Png(Blue));
        _session.ApplySyncState(state);
        _vm.CheckAccess();
        _vm.CheckAccess();
        Assert.Equal(Blue, _vm.Photo);
        Assert.Equal(2, _details);
        Assert.Equal(2, _photos.Calls.Count);
        Assert.NotEqual(_photos.Calls[0].Url, _photos.Calls[1].Url);
        _detail = _detail with { PhotoVersion = null };
        _session.ApplySyncState(state with { PlacePhotoVersion = 2 });
        _vm.CheckAccess();
        Assert.Null(_vm.Photo);
        Assert.True(_vm.IsUnlocked);
        Assert.Equal(3, _details);
        Assert.Equal(2, _photos.Calls.Count);
    }

    [Theory]
    [InlineData("place")]
    [InlineData("same-place")]
    [InlineData("session")]
    [InlineData("trip")]
    [InlineData("expiry")]
    [InlineData("dismissed")]
    public async Task Late_photo_never_survives_a_context_change(string reason)
    {
        await _session.SaveAsync(_account);
        Open();
        var pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _photos.Response = () => pending.Task;
        var load = _vm.RetryDetailCommand.ExecuteAsync(null);
        Assert.Equal(2, _photos.Calls.Count);
        Assert.Null(_vm.Photo);
        if (reason is "place" or "same-place")
        {
            _detail = _detail with { Id = reason == "place" ? Guid.NewGuid() : _place.Id, PhotoVersion = Guid.NewGuid() };
            _photos.Response = () => Task.FromResult(Png(Blue));
            Open(_detail);
        }
        else if (reason == "session") await _session.SaveAsync(_account);
        else if (reason == "trip") _session.MarkTripConfigured(Guid.NewGuid());
        else if (reason == "expiry") _session.ExpireIfCurrent(_session.ContextVersion);
        else _vm.Pause();
        pending.SetResult(Png(Red));
        await load.WaitAsync(TimeSpan.FromSeconds(3));
        if (reason is "place" or "same-place") Assert.Equal(Blue, _vm.Photo);
        else Assert.Null(_vm.Photo);
        if (reason is "session" or "trip" or "expiry") Assert.True(_vm.ShowBlocked);
    }

    [Fact]
    public async Task Invalid_detail_or_denied_photo_cannot_grant_access()
    {
        await _session.SaveAsync(_account);
        _detail = _detail with { Id = Guid.NewGuid() };
        Open();
        Assert.True(_vm.ShowBlocked);
        Assert.Empty(_photos.Calls);
        _detail = _detail with { Id = _place.Id };
        _photos.Response = () => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        Open();
        Assert.False(_session.HasKnownValidAccess);
        Assert.True(_vm.ShowBlocked);
        Assert.Null(_vm.Photo);
    }

    [Theory]
    [InlineData("en-US", "Best time", "What to order", "How to get in")]
    [InlineData("es", "Mejor hora", "Qué pedir", "Cómo entrar")]
    public void Editorial_data_is_localized_and_missing_sections_or_unknown_prices_are_not_invented(
        string culture, string time, string order, string entrance)
    {
        LocalizationResourceManager.Instance.SetCulture(culture);
        var info = PlaceInformation.From(_place with
        {
            Category = "Food", OriginalPrice = "¥1200", Attribution = "Test editor",
            ExtraDescription = "Best time: 12:00\nWhat to order: Ramen\nHow to get in: East",
            ReservationInstructions = "Phone", Rating = 4.2, RatingSource = "Source"
        });
        var facts = info.Facts.SelectMany(row => new[] { row.Left, row.Right }).OfType<PlaceField>().ToArray();
        Assert.Contains(new PlaceField(time, "12:00"), facts);
        Assert.Contains(facts, fact => fact.Value == "¥1200");
        Assert.Contains(facts, fact => fact.Value.EndsWith("Source", StringComparison.Ordinal));
        Assert.Contains(new PlaceField(order, "Ramen"), info.Sections);
        Assert.Contains(new PlaceField(entrance, "East"), info.Sections);
        Assert.Contains(info.Sections, section => section.Value == "Phone");
        Assert.Equal("Test editor", info.Credit);
        var empty = PlaceInformation.From(_place with { Description = "", IsPriceKnown = false, SuggestedDurationMinutes = 0 });
        Assert.Empty(empty.Facts);
        Assert.Empty(empty.Sections);
    }

    private static HttpResponseMessage Png(byte[] bytes, string mediaType = "image/png") =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) { Headers = { ContentType = new(mediaType) } } };

    private sealed class PhotoHandler : HttpMessageHandler
    {
        public readonly List<(string Url, string? Authorization, bool NoStore)> Calls = [];
        public Func<Task<HttpResponseMessage>> Response { get; set; } = () => Task.FromResult(Png(Red));
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add((request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.ToString(),
                request.Headers.CacheControl?.NoStore == true));
            return Response(); // A response already in flight can arrive after dismissal.
        }
    }
}
