extern alias Sync;

using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using S = Sync::TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class CatalogAccessTests : IDisposable
{
    private readonly AuthSessionService session = new();
    private readonly AuthSessionDto account = new(Guid.NewGuid(), "test@example.invalid", "Test", false, "synthetic", Guid.NewGuid());

    public void Dispose()
    {
        session.Clear();
        Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
    }

    private static MobileBootstrapDto Snapshot(Guid user, Guid trip, DateTimeOffset until)
    {
        var destination = new DestinationSummaryDto(Guid.NewGuid(), "City", "city", "XX", "", "");
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var grants = new UserEntitlementsDto(user, "", "", [ContentAccessLevel.Paid], [destination.Id], [first, second],
            [new(Guid.NewGuid(), ContentAccessLevel.Paid, destination.Id, first, until.AddDays(-1), until, "test"),
             new(Guid.NewGuid(), ContentAccessLevel.Paid, destination.Id, second, until.AddDays(-1), null, "test")]);
        RecommendationDto Place(string title, IReadOnlyList<Guid> packages) =>
            new(Guid.NewGuid(), destination.Id, title, "c", "n", "description", [], "", 35, 139, 60, null, null,
                ContentAccessLevel.Free, packages, null);
        var day = new DateOnly(2026, 1, 1);
        return new(DateTimeOffset.UtcNow, destination, grants,
            [Place("expiring", [first]), Place("other", [second]), Place("public", [])], [],
            new(trip, "Test", "City", day, day, [], 1));
    }

    [Fact]
    public async Task BootstrapDenialSurvivesReopeningAndRequiresFreshCatalogWithGrants()
    {
        var f = await MobileSyncFixture.SeedAsync();
        var full = Snapshot(f.Session.CurrentUserId!.Value, f.Session.CurrentTripId!.Value, DateTimeOffset.UtcNow.AddHours(1));
        f.Api.Bootstrap = full;
        Assert.Equal(3, (await f.Store.RefreshAsync(f.Session.Token))!.Recommendations.Count);
        f.Api.BootstrapStatus = S.ApiCallStatus.TransientFailure;
        Assert.Null(await f.Store.RefreshAsync(f.Session.Token));
        Assert.Equal(3, (await f.Store.GetCachedAsync())!.Value.Recommendations.Count);
        f.Api.BootstrapStatus = S.ApiCallStatus.Forbidden;
        Assert.Null(await f.Store.RefreshAsync(f.Session.Token));
        Assert.False(f.Store.HasFreshSnapshot());
        f.Restart();
        var denied = (await f.Store.GetCachedAsync())!.Value;
        Assert.Equal("public", Assert.Single(denied.Recommendations).Title);
        Assert.Empty(denied.Entitlements.PackageIds);
        Assert.Equal(f.Session.CurrentTripId, denied.Schedule!.TripId);
        f.Api.BootstrapStatus = S.ApiCallStatus.Success;
        f.Api.Bootstrap = full with { CatalogAvailable = false, Recommendations = [] };
        Assert.Empty((await f.Store.RefreshAsync(f.Session.Token))!.Entitlements.PackageIds);
        f.Api.Bootstrap = full;
        Assert.Equal(3, (await f.Store.RefreshAsync(f.Session.Token))!.Recommendations.Count);
        f.Restart();
        Assert.Equal(3, (await f.Store.GetCachedAsync())!.Value.Recommendations.Count);
    }

    [Fact]
    public async Task IncompleteCatalogCannotReusePaidPlacesAfterAChangeInGrants()
    {
        var f = await MobileSyncFixture.SeedAsync();
        var full = Snapshot(f.Session.CurrentUserId!.Value, f.Session.CurrentTripId!.Value, DateTimeOffset.UtcNow.AddHours(1));
        f.Api.Bootstrap = full;
        Assert.Equal(3, (await f.Store.RefreshAsync(f.Session.Token))!.Recommendations.Count);
        f.Api.Bootstrap = full with
        {
            CatalogAvailable = false,
            Recommendations = [],
            Entitlements = full.Entitlements with
            {
                PackageIds = [full.Entitlements.PackageIds[1]], Entitlements = [full.Entitlements.Entitlements[1]]
            }
        };
        var rescued = await f.Store.RefreshAsync(f.Session.Token);
        Assert.Equal(["other", "public"], rescued!.Recommendations.Select(p => p.Title));
        f.Restart();
        Assert.Equal(["other", "public"], (await f.Store.GetCachedAsync())!.Value.Recommendations.Select(p => p.Title));
    }

    [Fact]
    public async Task SyncRejectsOnlyCurrentUnauthorizedAndNeverApprovesFromCacheAfterDenial()
    {
        var f = await MobileSyncFixture.SeedAsync();
        f.Api.SyncStatus = S.ApiCallStatus.TransientFailure;
        await f.State.CheckAsync(true);
        Assert.True(f.Session.HasKnownValidAccess);
        f.Api.SyncStatus = S.ApiCallStatus.Forbidden;
        Assert.Null(await f.State.CheckAsync(true));
        Assert.True(f.Session.HasKnownValidAccess);
        f.Api.SyncStatus = S.ApiCallStatus.Unauthorized;
        f.Api.BeforeSyncResponse = () =>
        {
            f.Session.ContextVersion++;
            f.Session.Token = "replacement";
            return Task.CompletedTask;
        };
        Assert.Null(await f.State.CheckAsync(true));
        Assert.True(f.Session.HasKnownValidAccess);
        f.Api.BeforeSyncResponse = null;
        Assert.Null(await f.State.CheckAsync(true));
        Assert.False(f.Session.HasKnownValidAccess);
        Assert.Null(await f.Store.GetCachedAsync());
    }

    [Fact]
    public async Task DiscoverRevalidatesMemoryAndDiskByGrantAndDoesNotLiftDenialOnPlacesAlone()
    {
        await session.SaveAsync(account);
        var full = Snapshot(account.UserId, account.TripId!.Value, DateTimeOffset.UtcNow.AddHours(1));
        var api = new TravelCompanionApiClient();
        var disk = new OfflineCacheService();
        var bootstrap = new MobileBootstrapStore { Value = full };
        MobileDiscoverStore New() => new(api, session, disk, new(), NullLogger<MobileDiscoverStore>.Instance, bootstrap);
        var store = New();
        var data = new MobileDiscoverDto(DateTimeOffset.UtcNow, full.Destination, full.Recommendations);
        Task<ApiCallResult<MobileDiscoverDto>> Places() => Task.FromResult(ApiCallResult<MobileDiscoverDto>.Success(data));
        api.Discover = Places;
        Assert.NotNull(await store.RefreshAsync(account.Token));
        Assert.Equal(3, (await store.GetCachedAsync())!.Value.Recommendations.Count);
        bootstrap.Value = full with
        {
            Entitlements = full.Entitlements with
            {
                Entitlements = [full.Entitlements.Entitlements[0] with { ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1) },
                    full.Entitlements.Entitlements[1]]
            }
        };
        foreach (var reader in new[] { store, New() })
            Assert.Equal(["other", "public"], (await reader.GetCachedAsync())!.Value.Recommendations.Select(p => p.Title));
        api.Discover = () => Task.FromResult(new ApiCallResult<MobileDiscoverDto>(ApiCallStatus.Forbidden));
        Assert.Null(await store.RefreshAsync(account.Token));
        Assert.True(session.HasKnownValidAccess);
        Assert.False(store.HasFreshSnapshot());
        api.Discover = Places;
        Assert.Equal("public", Assert.Single((await store.RefreshAsync(account.Token))!.Recommendations).Title);
        Assert.Equal("public", Assert.Single((await New().GetCachedAsync())!.Value.Recommendations).Title);
        await session.SaveAsync(account with { TripId = Guid.NewGuid() });
        Assert.Null(await store.GetCachedAsync());
        Assert.Empty(CatalogAccess.Denial(session.CurrentUserId, session.CurrentTripId));
    }

    [Fact]
    public async Task RestrictedModeDropsPriorDiscoverMemoryAndMapEvenWhenUserTripAndSessionVersionStayTheSame()
    {
        await session.SaveAsync(account);
        var version = session.ContextVersion;
        var full = Snapshot(account.UserId, account.TripId!.Value, DateTimeOffset.UtcNow.AddHours(1));
        var api = new TravelCompanionApiClient
        {
            Discover = () => Task.FromResult(ApiCallResult<MobileDiscoverDto>.Success(
                new(DateTimeOffset.UtcNow, full.Destination, full.Recommendations)))
        };
        var bootstrap = new MobileBootstrapStore { Value = full };
        var discover = new MobileDiscoverStore(api, session, new(), new(), NullLogger<MobileDiscoverStore>.Instance, bootstrap);
        var map = new MapViewModel(session, bootstrap, new(), api, new(session, api), NullLogger<MapViewModel>.Instance);
        await map.EnsureLoadedAsync();
        Assert.Equal(3, map.MapRecommendations.Count);
        Assert.Equal(3, (await discover.RefreshAsync(account.Token))!.Recommendations.Count);
        Assert.True(discover.HasFreshSnapshot());
        session.ApplySyncState(new(new(false, false, false, false, false), DateTimeOffset.UtcNow.AddDays(1),
            account.TripId, full.Destination.Id, full.Destination.Slug, 10, 1, 0, 0, 0, AccessMode: SessionAccessMode.BuilderReadOnly));
        Assert.Equal(version, session.ContextVersion);
        Assert.False(discover.HasFreshSnapshot());
        Assert.Null(await discover.GetCachedAsync());
        map.CheckAccess(DateTimeOffset.UtcNow);
        Assert.Empty(map.MapRecommendations);
        Assert.Empty(map.VisibleNearbyRecommendations);
    }

    [Fact]
    public async Task DiscoverUnauthorizedCannotExpireReplacementTokenButCurrentDenialPersists()
    {
        await session.SaveAsync(account);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reply = new TaskCompletionSource<ApiCallResult<MobileDiscoverDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var api = new TravelCompanionApiClient { Discover = () => { entered.TrySetResult(); return reply.Task; } };
        var store = new MobileDiscoverStore(api, session, new(), new(), NullLogger<MobileDiscoverStore>.Instance);
        var request = store.RefreshAsync(account.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await session.SaveAsync(account with { Token = "replacement" });
        reply.SetResult(new(ApiCallStatus.Unauthorized));
        Assert.Null(await request);
        Assert.True(session.HasKnownValidAccess);
        Assert.Null(await store.RefreshAsync("replacement"));
        Assert.False(session.HasKnownValidAccess);
        Assert.False(new AuthSessionService().HasKnownValidAccess);
        Assert.Null(await store.GetCachedAsync());
    }

    [Theory]
    [InlineData(ApiCallStatus.NotFound)]
    [InlineData(ApiCallStatus.Forbidden)]
    [InlineData(ApiCallStatus.Unauthorized)]
    [InlineData(ApiCallStatus.TransientFailure)]
    public async Task Booking_keeps_personal_notes_but_withdraws_cached_editorial_on_denial(ApiCallStatus status)
    {
        await session.SaveAsync(account);
        Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
        var full = Snapshot(account.UserId, account.TripId!.Value, DateTimeOffset.UtcNow.AddHours(1));
        var api = new TravelCompanionApiClient
        {
            PlaceDetail = (_, _) => Task.FromResult(new ApiCallResult<RecommendationDto>(status))
        };
        var disk = new OfflineCacheService();
        var links = new ReservationDocumentLinkStore(disk, session);
        var detail = new ScheduleItemDetailViewModel(api, session, new() { Value = full }, disk,
            new(disk, session, api, links), links);
        var item = MobileSyncFixture.Item("Personal", 8) with
        {
            Owner = ItineraryItemOwner.Traveler, RecommendationId = full.Recommendations[0].Id,
            PlanningKind = ScheduleItemKind.ConfirmedReservation, Notes = "Personal", CuratedNotes = "Editorial"
        };
        detail.ApplyQueryAttributes(new Dictionary<string, object> { ["ScheduleItem"] = item });
        Assert.Equal("Personal", detail.NotesText);
        Assert.Equal(status == ApiCallStatus.TransientFailure ? "Editorial" : "", detail.CuratedNotes);
        Assert.Equal(status != ApiCallStatus.Unauthorized, session.HasKnownValidAccess);
        Assert.Equal(status == ApiCallStatus.Forbidden, CatalogAccess.Denial(account.UserId, account.TripId).Length > 0);
    }

    [Fact]
    public async Task TodayWithdrawsExpiredSuggestionAndEditorialTextButRetainsPersonalActivityAndBooking()
    {
        await session.SaveAsync(account);
        var until = DateTimeOffset.UtcNow.AddHours(1);
        var full = Snapshot(account.UserId, account.TripId!.Value, until);
        var place = full.Recommendations[0];
        var personal = MobileSyncFixture.Item("Personal", 8) with
        {
            Owner = ItineraryItemOwner.Traveler, RecommendationId = place.Id,
            Notes = "Personal notes", CuratedNotes = "Editorial"
        };
        var booking = personal with { Owner = ItineraryItemOwner.Yuku, PlanningKind = ScheduleItemKind.ConfirmedReservation };
        var active = CatalogAccess.Active(session, full.Entitlements, until);
        Assert.Same(place, ScheduleRecommendationFallback.Project(place, personal, full.Entitlements));
        Assert.Null(ScheduleRecommendationFallback.Project(place, null, active));
        Assert.Same(full.Recommendations[1], ScheduleRecommendationFallback.Project(full.Recommendations[1], null, active));
        var fallback = ScheduleRecommendationFallback.Project(place, personal, active);
        Assert.NotNull(fallback);
        var visible = new TodayLocationViewModel(fallback, null, true, personal);
        Assert.Equal(personal.Notes, visible.Notes);
        Assert.True(visible.CanEdit);
        Assert.Empty(visible.Recommendation.Description);
        Assert.Equal(booking.Title, ScheduleRecommendationFallback.Project(place, booking, active)!.Title);
        Assert.True(CalendarExchange.CanExportItem(booking, true, SessionAccessMode.Trip, place, active));
        Assert.True(CalendarExchange.CanExportItem(personal, true, SessionAccessMode.Trip, place, active));
        Assert.False(CalendarExchange.CanExportItem(personal with { Owner = ItineraryItemOwner.Yuku },
            true, SessionAccessMode.Trip, place, active));
    }

    [Fact]
    public async Task Paid_map_uses_local_results_first_and_ignores_a_late_external_response()
    {
        await session.SaveAsync(account with
        {
            AccessMode = SessionAccessMode.Builder,
            ExperienceMode = ExperienceMode.SelfServiceBuilder,
            Capabilities = new(true, true, true, false, false)
        });
        var snapshot = Snapshot(account.UserId, account.TripId!.Value, DateTimeOffset.UtcNow.AddDays(1));
        var museum = snapshot.Recommendations[0] with { Title = "Museo Sakura" };
        var bootstrap = new MobileBootstrapStore { Value = snapshot with { Recommendations = [museum] } };
        var external = museum with
        {
            Id = Guid.Empty, Title = "Ramen Nube", PackageIds = [], Provider = "Google", ProviderPlaceId = "test-ramen"
        };
        var pending = new TaskCompletionSource<ApiCallResult<IReadOnlyList<RecommendationDto>>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var queries = new List<PlaceSearchRequest>();
        var api = new TravelCompanionApiClient
        {
            SearchPlaces = query =>
            {
                queries.Add(query);
                return pending.Task;
            }
        };
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        var map = new MapViewModel(session, bootstrap, new(), api, new(session, api), NullLogger<MapViewModel>.Instance);
        await map.EnsureLoadedAsync();
        Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
        map.SearchText = "Sakura";
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Equal(museum.Id, Assert.Single(map.VisibleNearbyRecommendations).Id);
        Assert.Equal(string.Format(LocalizationResourceManager.Instance["MapPageSinglePlace"], 1, 1), map.PageSummary);
        Assert.Empty(queries);

        map.SearchText = "Ramen Nube";
        var delayed = map.SearchCommand.ExecuteAsync(null);
        var search = Assert.Single(queries);
        Assert.True(search.IncludeGoogle);
        Assert.Equal("Ramen Nube", search.Query);
        map.SearchText = "Museo";
        await map.SearchCommand.ExecuteAsync(null);
        pending.SetResult(ApiCallResult<IReadOnlyList<RecommendationDto>>.Success([external]));
        await delayed;
        Assert.Equal(museum.Id, Assert.Single(map.VisibleNearbyRecommendations).Id);
        Assert.Single(queries);

        map.SearchText = "Ramen Nube";
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Equal(external.SelectionKey, Assert.Single(map.VisibleNearbyRecommendations).SelectionKey);

        api.SearchPlaces = _ => Task.FromResult(ApiCallResult<IReadOnlyList<RecommendationDto>>.TransientFailure());
        map.SearchText = "Bosque";
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Empty(map.VisibleNearbyRecommendations);
        Assert.False(string.IsNullOrWhiteSpace(map.StatusMessage));
        map.SearchText = "Sakura";
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Equal(museum.Id, Assert.Single(map.VisibleNearbyRecommendations).Id);
        Assert.True(string.IsNullOrWhiteSpace(map.StatusMessage));
    }

    [Fact]
    public async Task OfflineClockRemovesOpenMapSelectionAndDetailButKeepsOtherGrantAndPublicPlaces()
    {
        await session.SaveAsync(account);
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        var until = DateTimeOffset.UtcNow.AddHours(1);
        var full = Snapshot(account.UserId, account.TripId!.Value, until);
        var expiring = full.Recommendations[0];
        var bootstrap = new MobileBootstrapStore { Value = full };
        var api = new TravelCompanionApiClient();
        MapViewModel NewMap() => new(session, bootstrap, new(), api, new(session, api), NullLogger<MapViewModel>.Instance);
        var map = NewMap();
        await map.EnsureLoadedAsync();
        await map.SelectRecommendationCommand.ExecuteAsync(expiring);
        var detail = new RecommendationDetailViewModel(new(session, api), api, session, bootstrap);
        var query = new Dictionary<string, object> { ["Recommendation"] = expiring, ["IsUnlocked"] = true };
        detail.ApplyQueryAttributes(query);
        Assert.True(detail.IsUnlocked);
        Assert.Equal(expiring.Id, detail.Recommendation!.Id);
        Assert.Equal(expiring.Id, map.SelectedRecommendation!.Id);
        map.CheckAccess(until);
        detail.CheckAccess(until);
        Assert.Null(map.SelectedRecommendation);
        Assert.Null(detail.Recommendation);
        Assert.False(detail.ShowFavorite);
        Assert.Equal(["other", "public"], map.VisibleNearbyRecommendations.Select(p => p.Title));
        Assert.Equal(["other", "public"], map.MapRecommendations.Select(p => p.Title));
        bootstrap.Value = full with { Entitlements = ContentAccessPolicy.ActiveAt(full.Entitlements, until) };
        detail.ApplyQueryAttributes(query);
        Assert.False(detail.IsUnlocked);
        var reopened = NewMap();
        await reopened.EnsureLoadedAsync();
        await reopened.SelectRecommendationCommand.ExecuteAsync(expiring);
        Assert.Null(reopened.SelectedRecommendation);
        Assert.Equal(["other", "public"], reopened.MapRecommendations.Select(p => p.Title));
    }
}
