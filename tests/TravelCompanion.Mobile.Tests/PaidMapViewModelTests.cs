using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class PaidMapViewModelTests : IDisposable
{
    private readonly AuthSessionService session = new();
    private readonly TravelCompanionApiClient api = new();
    private readonly MobileBootstrapStore bootstrap = new();
    private readonly Guid destination = Guid.NewGuid();
    private readonly Shell previousShell = Shell.Current;
    private readonly FavoritesService favorites;
    private readonly MapViewModel map;

    public PaidMapViewModelTests()
    {
        favorites = new(session, api);
        map = new(session, bootstrap, new(), api, favorites, NullLogger<MapViewModel>.Instance);
        Shell.Current = new();
        Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
    }

    public void Dispose()
    {
        map.ResetForNewSession();
        session.Clear();
        Shell.Current = previousShell;
        Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
    }

    private RecommendationDto Place(string title, string city = "Kyoto", string category = "Culture") =>
        new(Guid.NewGuid(), destination, title, category, $"{city}, Central, Japan", "A place to visit.",
            [], "", 35, 136, 45, null, null, ContentAccessLevel.Free, [], null);

    private async Task LoadAsync(params RecommendationDto[] places)
    {
        var user = Guid.NewGuid();
        await session.SaveAsync(new(user, "synthetic@example.test", "Test", false, "synthetic", Guid.NewGuid(),
            AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder,
            Capabilities: new(true, true, true, false, false)));
        bootstrap.Value = new(DateTimeOffset.UtcNow, new(destination, "Japan", "japon", "Japan", "", ""),
            new(user, "", "", [], [], [], []), places, [], null);
        await map.EnsureLoadedAsync();
    }

    private Task City(string key) => map.SelectCityCommand.ExecuteAsync(map.CityFilters.Single(o => o.Key == key));
    private Task Category(string key) => map.SelectCategoryCommand.ExecuteAsync(map.CategoryFilters.Single(o => o.Key == key));

    [Theory]
    [InlineData("Museo.", null, "")]
    [InlineData("MUSEUM", "Patio tranquilo.", "Patio tranquilo.")]
    [InlineData("Patio tranquilo.", "Patio tranquilo", "Patio tranquilo.")]
    [InlineData("Museo de arte.", "En el jardín.", "Museo de arte.\n\nEn el jardín.")]
    public async Task Paid_map_suppresses_redundant_copy_but_keeps_useful_descriptions(
        string description, string? extra, string expected)
    {
        var place = Place("Galería") with { RefinedType = "Museum", Description = description, ExtraDescription = extra };
        await LoadAsync(place);
        await map.SelectRecommendationCommand.ExecuteAsync(place);
        Assert.Equal(expected, map.SelectedRecommendationDescription);
        Assert.Equal(expected.Length > 0, map.ShowSelectedRecommendationDescription);
    }

    [Fact]
    public async Task Offline_search_keeps_the_local_catalog_and_distinguishes_retry_from_no_matches()
    {
        var local = Place("Garden");
        await LoadAsync(local);
        var calls = 0;
        api.SearchPlaces = _ => Task.FromResult(++calls == 1
            ? ApiCallResult<IReadOnlyList<RecommendationDto>>.TransientFailure()
            : ApiCallResult<IReadOnlyList<RecommendationDto>>.Success([]));
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        map.SearchText = "Unlisted";
        await map.SearchCommand.ExecuteAsync(null);
        Assert.True(map.ShowOfflineSearch);
        Assert.False(map.ShowEmptyState);
        Assert.Equal(0, calls);
        Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
        await map.SearchCommand.ExecuteAsync(null);
        Assert.True(map.CanRetrySearch);
        Assert.False(map.ShowEmptyState);
        await map.SearchCommand.ExecuteAsync(null);
        Assert.False(map.CanRetrySearch);
        Assert.True(map.ShowEmptyState);
        map.SearchText = "";
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Equal(local.Id, Assert.Single(map.MapRecommendations).Id);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task Removing_search_access_clears_external_pins_selection_and_cache_without_losing_catalog()
    {
        var local = Place("Garden");
        var external = Place("Museum") with { Id = Guid.Empty, Provider = "Google", ProviderPlaceId = "external-test" };
        await LoadAsync(local);
        var requests = 0;
        api.SearchPlaces = _ =>
        {
            requests++;
            return Task.FromResult(ApiCallResult<IReadOnlyList<RecommendationDto>>.Success([external]));
        };
        map.SearchText = "Museum";
        await map.SearchCommand.ExecuteAsync(null);
        await map.SelectRecommendationCommand.ExecuteAsync(external);
        var old = Assert.IsType<RecommendationDto>(map.SelectedRecommendation);

        session.ApplyCapabilities(new(true, false, true, false, false));
        await map.AddToItineraryCommand.ExecuteAsync(old);
        map.CheckAccess(DateTimeOffset.UtcNow);
        Assert.Empty(Shell.Current.Navigations);
        Assert.Null(map.SelectedRecommendation);
        Assert.Empty(map.MapRecommendations);
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Equal(1, requests);
        map.SearchText = "";
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Equal(local.Id, Assert.Single(map.MapRecommendations).Id);

        session.ApplyCapabilities(new(true, true, true, false, false));
        map.SearchText = "Museum";
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Equal(2, requests);
        Assert.Equal(external.SelectionKey, Assert.Single(map.MapRecommendations).SelectionKey);
    }

    [Fact]
    public async Task Switching_paid_profiles_then_free_rejects_late_search_and_stale_parameter_in_same_destination()
    {
        var firstPlace = Place("Garden");
        await LoadAsync(firstPlace);
        await map.SelectRecommendationCommand.ExecuteAsync(firstPlace);
        var oldSelection = Assert.IsType<RecommendationDto>(map.SelectedRecommendation);
        var response = new TaskCompletionSource<ApiCallResult<IReadOnlyList<RecommendationDto>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        api.SearchPlaces = _ => response.Task;
        map.SearchText = "Unlisted";
        var pending = map.SearchCommand.ExecuteAsync(null);
        await LoadAsync(firstPlace with { Title = "Current" });
        response.SetResult(ApiCallResult<IReadOnlyList<RecommendationDto>>.FromStatusCode(System.Net.HttpStatusCode.Unauthorized));
        await pending;
        Assert.True(session.HasKnownValidAccess);
        Assert.Equal("Current", Assert.Single(map.MapRecommendations).Title);
        Assert.Null(map.SelectedRecommendation);
        Assert.Empty(map.SearchText);
        await map.AddToItineraryCommand.ExecuteAsync(oldSelection);
        Assert.Empty(Shell.Current.Navigations);

        var current = Assert.Single(map.MapRecommendations);
        await map.SelectRecommendationCommand.ExecuteAsync(current);
        await session.SaveAsync(new(Guid.NewGuid(), "", "Free", false, "synthetic", null,
            AccessMode: SessionAccessMode.FreeMapPreview, ExperienceMode: ExperienceMode.SelfServiceBuilder,
            Capabilities: new(false, false, false, false, true)));
        map.CheckAccess(DateTimeOffset.UtcNow);
        Assert.Empty(map.MapRecommendations);
        Assert.Empty(map.CityFilters);
        Assert.Null(map.SelectedRecommendation);
        Assert.False(map.CanSearchGoogle);
        await map.AddToItineraryCommand.ExecuteAsync(current);
        Assert.Empty(Shell.Current.Navigations);
    }

    [Fact]
    public async Task Filters_intersect_with_the_destination_and_same_coordinate_places_browse_across_pages()
    {
        var museums = Enumerable.Range(1, 12).Select(i => Place($"Gallery {i:00}")).ToArray();
        var cafe = Place("Bistro", category: "Food");
        var other = Place("Gallery Kyoto", "Osaka");
        var unknown = Place("Kyoto by night") with { Neighborhood = "Unstructured text" };
        var wrongDestination = Place("Wrong", "City") with { DestinationId = Guid.NewGuid() };
        await LoadAsync([.. museums, cafe, other, unknown, wrongDestination]);
        Assert.Equal(15, map.TotalItems);
        Assert.Equal(["", "Kyoto", "Osaka"], map.CityFilters.Select(o => o.Key).Order());
        await City("Kyoto");
        await Category("Culture");
        Assert.Equal(museums.Select(x => x.Id), map.MapRecommendations.Select(x => x.Id));
        Assert.Equal(10, map.VisibleNearbyRecommendations.Count);
        await map.SelectRecommendationCommand.ExecuteAsync(museums[9]);
        await map.SelectNextRecommendationCommand.ExecuteAsync(null);
        Assert.Equal(2, map.CurrentPage);
        Assert.Equal("11 / 12", map.SelectedRecommendationPosition);
        Assert.Equal(museums[10].Id, map.SelectedRecommendation!.Id);
        Assert.Contains("45", map.SelectedRecommendationMeta);
        Assert.Contains("Central", map.SelectedRecommendationMeta);
        await map.SelectPreviousRecommendationCommand.ExecuteAsync(null);
        Assert.Equal(1, map.CurrentPage);
        await Category("Food");
        Assert.Null(map.SelectedRecommendation);
        Assert.Equal(cafe.Id, Assert.Single(map.MapRecommendations).Id);
        await map.SelectRecommendationCommand.ExecuteAsync(cafe);
        Assert.False(map.CanBrowseSelectedRecommendations);
        await City("Osaka");
        Assert.Empty(map.MapRecommendations);
        Assert.True(map.ShowEmptyState);
        await Category("Food");
        Assert.Equal(other.Id, Assert.Single(map.VisibleNearbyRecommendations).Id);
        await City("Osaka");
        Assert.Equal(15, map.MapRecommendations.Count);
        map.SearchText = "Bistro";
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Equal(cafe.Id, Assert.Single(map.MapRecommendations).Id);
        await map.SelectRecommendationCommand.ExecuteAsync(other);
        Assert.Null(map.SelectedRecommendation);
    }

    [Fact]
    public async Task A_new_city_cancels_the_previous_search_and_restricts_results_and_cache()
    {
        await LoadAsync(Place("Gallery"), Place("Cafe", "Osaka"));
        var late = new TaskCompletionSource<ApiCallResult<IReadOnlyList<RecommendationDto>>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var queries = new List<string?>();
        var kyoto = Place("Old") with { Id = Guid.Empty, Provider = "Google", ProviderPlaceId = "old" };
        var osaka = Place("New", "Osaka") with { Id = Guid.Empty, Provider = "Google", ProviderPlaceId = "new" };
        api.SearchPlaces = search =>
        {
            queries.Add(search.City);
            return search.City == "Kyoto" ? late.Task : Task.FromResult(
                ApiCallResult<IReadOnlyList<RecommendationDto>>.Success([osaka, kyoto]));
        };
        await City("Kyoto");
        map.SearchText = "Matcha";
        var pending = map.SearchCommand.ExecuteAsync(null);
        await City("Osaka");
        late.SetResult(ApiCallResult<IReadOnlyList<RecommendationDto>>.Success([kyoto]));
        await pending;
        Assert.Equal(["Kyoto", "Osaka"], queries);
        Assert.Equal(osaka.SelectionKey, Assert.Single(map.MapRecommendations).SelectionKey);
        await map.SelectRecommendationCommand.ExecuteAsync(osaka);
        Assert.False(map.ShowOpenDetail);
        await map.OpenDetailCommand.ExecuteAsync(null);
        Assert.Empty(Shell.Current.Navigations);
        await City("Kyoto");
        Assert.Equal(3, queries.Count);
        Assert.Equal(kyoto.SelectionKey, Assert.Single(map.MapRecommendations).SelectionKey);
        await Category("favorites");
        Assert.Empty(map.MapRecommendations);
        Assert.Equal(3, queries.Count);
    }

    [Fact]
    public async Task Returning_from_detail_observes_offline_toggles_with_and_without_the_favorite_filter()
    {
        var selected = Place("Temple");
        var detailRequests = 0;
        api.PlaceDetail = (id, _) =>
        {
            detailRequests++;
            Assert.Equal(selected.Id, id);
            return Task.FromResult(ApiCallResult<RecommendationDto>.Success(selected with { IsFavorite = false }));
        };
        api.SaveFavorite = (_, _, _) => Task.FromResult(ApiCallStatus.TransientFailure);
        await LoadAsync(selected, Place("Other"));
        Assert.Equal(0, detailRequests);
        await map.SelectRecommendationCommand.ExecuteAsync(selected);
        Assert.Equal(1, detailRequests);
        await map.OpenDetailCommand.ExecuteAsync(null);
        var navigation = Assert.Single(Shell.Current.Navigations);
        Assert.Equal("RecommendationDetailPage", navigation.Route);
        var detail = new RecommendationDetailViewModel(favorites, api, session, bootstrap);
        detail.ApplyQueryAttributes(navigation.Parameters);
        await detail.ToggleFavoriteCommand.ExecuteAsync(null);
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        await map.EnsureLoadedAsync();
        Assert.True(map.IsSelectedFavorite);
        Assert.True(map.SelectedRecommendation!.IsFavorite);
        Assert.False(map.ShowFavoriteHint);
        await Category("favorites");
        Assert.True(map.ShowFavoriteHint);
        Assert.False(string.IsNullOrWhiteSpace(map.FavoriteHint));
        Assert.Equal(selected.Id, Assert.Single(map.MapRecommendations).Id);
        await map.SelectRecommendationCommand.ExecuteAsync(selected);
        Assert.True(map.SelectedRecommendation!.IsFavorite);
        await detail.ToggleFavoriteCommand.ExecuteAsync(null);
        await map.EnsureLoadedAsync();
        Assert.Empty(map.VisibleNearbyRecommendations);
        Assert.Null(map.SelectedRecommendation);
        Assert.Equal(2, detailRequests);
    }

    [Fact]
    public async Task Known_locations_are_not_recovered_by_scanning_pins_or_shared_across_profiles()
    {
        var place = Place("Museum");
        var details = 0;
        api.PlaceDetail = (_, _) =>
        {
            details++;
            return Task.FromResult(ApiCallResult<RecommendationDto>.Success(place with { IsFavorite = true }));
        };
        await LoadAsync(place, Place("Gallery"));
        await Category("favorites");
        Assert.Empty(map.VisibleNearbyRecommendations);
        Assert.Equal(0, details);
        await Category("favorites");
        await map.SelectRecommendationCommand.ExecuteAsync(place);
        Assert.True(map.IsSelectedFavorite);
        Assert.Equal(1, details);
        await Category("favorites");
        Assert.Equal(place.Id, Assert.Single(map.MapRecommendations).Id);
        var firstUser = session.CurrentUserId!.Value;
        var firstContext = session.ContextVersion;
        await LoadAsync(place);
        await favorites.ObserveAsync(firstUser, place.Id, true, firstContext);
        Assert.False(map.ShowFavoriteHint);
        Assert.Null(map.SelectedRecommendation);
        await Category("favorites");
        Assert.Empty(map.MapRecommendations);
        Assert.Equal(1, details);
    }

    [Theory]
    [InlineData(ApiCallStatus.NotFound)]
    [InlineData(ApiCallStatus.Forbidden)]
    public async Task A_place_removed_by_the_server_disappears_even_from_known_favorites(ApiCallStatus status)
    {
        var removed = Place("Temple");
        await LoadAsync(removed, Place("Gallery"));
        await favorites.ToggleAsync(removed.Id);
        await Category("favorites");
        Assert.Single(map.MapRecommendations);
        api.PlaceDetail = (_, _) => Task.FromResult(new ApiCallResult<RecommendationDto>(status));
        await map.SelectRecommendationCommand.ExecuteAsync(removed);
        await map.EnsureLoadedAsync();
        Assert.Null(map.SelectedRecommendation);
        Assert.Empty(map.MapRecommendations);
        await Category("favorites");
        Assert.Equal("Gallery", Assert.Single(map.MapRecommendations).Title);
        await map.SelectRecommendationCommand.ExecuteAsync(removed);
        Assert.Null(map.SelectedRecommendation);
    }

    [Fact]
    public async Task A_denied_write_expires_access_and_a_late_denial_cannot_expire_the_next_user()
    {
        var place = Place("Temple");
        await LoadAsync(place);
        var pending = new TaskCompletionSource<ApiCallStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        api.SaveFavorite = (_, _, _) => pending.Task;
        var previousWrite = favorites.ToggleAsync(place.Id);
        await LoadAsync(place);
        pending.SetResult(ApiCallStatus.Unauthorized);
        await previousWrite;
        Assert.True(session.HasKnownValidAccess);
        Assert.Empty(favorites.KnownIds());

        await favorites.ToggleAsync(place.Id);
        Assert.False(session.HasKnownValidAccess);
        map.CheckAccess(DateTimeOffset.UtcNow);
        Assert.Empty(map.MapRecommendations);
        Assert.Empty(favorites.KnownIds());
    }

    [Fact]
    public async Task Switching_cities_cancels_the_selected_detail_and_rejects_late_favorites()
    {
        var kyoto = Place("Temple");
        await LoadAsync(kyoto, Place("Park", "Osaka"));
        CancellationToken request = default;
        var response = new TaskCompletionSource<ApiCallResult<RecommendationDto>>();
        api.PlaceDetail = (_, token) => { request = token; return response.Task; };
        await map.SelectRecommendationCommand.ExecuteAsync(kyoto);
        Assert.True(map.IsSelectedRecommendationLoading);
        await City("Osaka");
        Assert.True(request.IsCancellationRequested);
        response.SetResult(ApiCallResult<RecommendationDto>.Success(kyoto with { IsFavorite = true }));
        await map.EnsureLoadedAsync();
        Assert.Empty(favorites.KnownIds());
        Assert.Null(map.SelectedRecommendation);
        Assert.False(map.IsSelectedRecommendationLoading);
        Assert.Equal("Park", Assert.Single(map.MapRecommendations).Title);
    }
}
