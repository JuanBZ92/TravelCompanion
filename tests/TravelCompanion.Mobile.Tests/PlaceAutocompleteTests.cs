using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class PlaceAutocompleteTests
{
    private static readonly DateOnly Transfer = new(2027, 5, 13);
    private static RecommendationDto Museum() => new(Guid.NewGuid(), Guid.NewGuid(), "Museo Sakura", "Museum",
        "Tokyo, Japan", "Synthetic", [], "low", 35, 139, 60, null, null, ContentAccessLevel.Free, [], null)
        { ProviderPlaceId = "synthetic-catalog" };

    private static void Cache(ItineraryEditorFixture f, RecommendationDto place) =>
        f.Bootstrap.Value = new(DateTimeOffset.UtcNow, new(place.DestinationId, "Japan", "japon", "Japan", "", ""),
            new(f.Session.CurrentUserId!.Value, "", "", [], [], [], []), [place], [], null);

    private static BuilderSetupViewModel Hotels(ItineraryEditorFixture f) => new(f.Api, f.Session, new(), f.Bootstrap,
        new(), new(f.Api, f.Session, new(), new(), NullLogger<BuilderTripStore>.Instance), new());

    private static Task StartFreeAsync(ItineraryEditorFixture f) =>
        f.Session.SaveAsync(new(f.Session.CurrentUserId!.Value, "preview@example.test", "Preview", false, "free",
            f.Setup.TripId, AccessMode: SessionAccessMode.FreeMapPreview, ExperienceMode: ExperienceMode.SelfServiceBuilder,
            Capabilities: new(false, true, true, false, false, false),
            TrialAccess: new(true, TrialAccessState.Editing, null, null, 2, 0, "EUR", null)
                { FreePolicy = FreeAccessPolicy.PersistentFree }));

    [Fact]
    public async Task Free_editor_uses_only_free_unbundled_places_from_the_cached_destination()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        await StartFreeAsync(f);
        var place = Museum();
        Cache(f, place);
        f.Bootstrap.Value = f.Bootstrap.Value! with
        {
            Recommendations = [
                place with { Id = Guid.NewGuid(), DestinationId = Guid.NewGuid() },
                place with { Id = Guid.NewGuid(), AccessLevel = ContentAccessLevel.Subscription },
                place with { Id = Guid.NewGuid(), PackageIds = [Guid.NewGuid()] },
                place
            ]
        };
        var requests = 0;
        f.Api.Autocomplete = (_, _, _) => { requests++; throw new InvalidOperationException(); };
        await f.Editor.InitializeManualAsync(Transfer, "afternoon");
        f.Editor.LocationName = "Sakura";
        await f.Editor.SearchPlaceSuggestionsAsync();
        Assert.Equal(place.Id, Assert.Single(f.Editor.PlaceSuggestions).RecommendationId);
        f.Editor.LocationName = "Unlisted";
        await f.Editor.SearchPlaceSuggestionsAsync();
        Assert.Empty(f.Editor.PlaceSuggestions);
        Assert.Equal(LocalizationResourceManager.Instance["MapSearchEmpty"], f.Editor.PlaceSearchMessage);
        Assert.Equal(0, requests);
    }

    [Fact]
    public async Task Free_visit_requires_a_selected_result_even_after_changing_the_place()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        await StartFreeAsync(f);
        var place = Museum();
        Cache(f, place);
        await f.Editor.InitializeManualAsync(Transfer, "afternoon");
        Assert.False(f.Editor.AllowsManualPlace);
        Assert.False(f.Editor.ShowTitleSection);
        Assert.Equal(LocalizationResourceManager.Instance["ItemFindFreePlace"], f.Editor.PlacePlaceholder);
        f.Editor.LocationName = "Sakura";
        await f.Editor.SearchPlaceSuggestionsAsync();
        await f.Editor.SelectPlaceAsync(Assert.Single(f.Editor.PlaceSuggestions));
        Assert.True(f.Editor.ShowTitleSection);
        Assert.Equal(place.Title, f.Editor.TitleText);
        f.Editor.ChangePlaceCommand.Execute(null);
        f.Editor.LocationName = "Other";
        await f.Editor.SaveCommand.ExecuteAsync(null);
        Assert.Empty(f.Writes);
        Assert.False(f.Editor.ShowTitleSection);
        Assert.Equal(LocalizationResourceManager.Instance["ItemChooseFreePlace"], f.Editor.PlaceSearchMessage);
    }

    [Fact]
    public async Task Free_editor_does_not_offer_stale_matches_when_the_catalog_is_unavailable()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        await StartFreeAsync(f);
        Cache(f, Museum());
        f.Bootstrap.Value = f.Bootstrap.Value! with { CatalogAvailable = false };
        var requests = 0;
        f.Api.Autocomplete = (_, _, _) => { requests++; throw new InvalidOperationException(); };
        await f.Editor.InitializeManualAsync(Transfer, "afternoon");
        f.Editor.LocationName = "Sakura";
        await f.Editor.SearchPlaceSuggestionsAsync();
        Assert.Empty(f.Editor.PlaceSuggestions);
        Assert.Equal(LocalizationResourceManager.Instance["MapSearchFailed"], f.Editor.PlaceSearchMessage);
        Assert.Equal(0, requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Free_editor_without_cache_discards_external_or_malformed_suggestions_before_selection(bool includeCatalog)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        await StartFreeAsync(f);
        var place = Museum();
        var results = new List<PlaceSuggestionDto>
        {
            new("external", "Sakura Google", "Tokyo"),
            new("external-with-id", "Sakura Google", "Tokyo", "Google", Guid.NewGuid()),
            new("yuku:unknown", "Sakura", "Tokyo", "YUKU"),
            new($"yuku:{Guid.Empty:N}", "Sakura", "Tokyo", "YUKU", Guid.Empty),
            new($"yuku:{place.Id:N}", "Sakura", "Tokyo", "YUKU", Guid.NewGuid())
        };
        if (includeCatalog)
            results.Add(new($"yuku:{place.Id:N}", place.Title, place.Neighborhood, "YUKU", place.Id));
        f.Api.Autocomplete = (_, _, _) => Task.FromResult<IReadOnlyList<PlaceSuggestionDto>>(results);
        var details = 0;
        f.Api.PlaceDetails = (_, _, _) => { details++; throw new InvalidOperationException(); };
        await f.Editor.InitializeManualAsync(Transfer, "afternoon");
        f.Editor.LocationName = "Sakura";
        await f.Editor.SearchPlaceSuggestionsAsync();
        if (includeCatalog)
        {
            var selection = Assert.Single(f.Editor.PlaceSuggestions);
            Assert.Equal(place.Id, selection.RecommendationId);
            await f.Editor.SelectPlaceAsync(selection);
            await f.Editor.SaveCommand.ExecuteAsync(null);
            Assert.Equal(place.Id, Assert.Single(f.Writes).Request.RecommendationId);
        }
        else
        {
            Assert.Empty(f.Editor.PlaceSuggestions);
            Assert.Equal(LocalizationResourceManager.Instance["MapSearchEmpty"], f.Editor.PlaceSearchMessage);
        }
        Assert.Equal(0, details);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_unreadable_catalog_is_not_an_authorized_empty_search(bool throws)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        Cache(f, Museum());
        f.Bootstrap.Value = f.Bootstrap.Value! with { CatalogAvailable = false };
        if (throws) f.Bootstrap.ReadCached = _ => throw new IOException("unavailable");
        var requests = 0;
        f.Api.SearchPlaces = _ => { requests++; throw new InvalidOperationException(); };
        f.Api.Autocomplete = (_, _, _) => { requests++; throw new InvalidOperationException(); };
        var map = new MapViewModel(f.Session, f.Bootstrap, new(), f.Api, new(f.Session, f.Api), NullLogger<MapViewModel>.Instance);
        await map.EnsureLoadedAsync();
        map.SearchText = "Unlisted";
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Equal(LocalizationResourceManager.Instance["MapSearchFailed"], map.StatusMessage);
        var hotels = Hotels(f);
        var segment = new BuilderSegmentViewModel { City = "Tokyo", HotelName = "Unlisted" };
        hotels.Segments.Add(segment);
        await hotels.SearchHotelSuggestionsAsync(segment);
        Assert.Equal(LocalizationResourceManager.Instance["SetupSearchUnavailable"], hotels.StatusMessage);
        await f.Editor.InitializeManualAsync(Transfer, "afternoon");
        f.Editor.LocationName = "Unlisted";
        await f.Editor.SearchPlaceSuggestionsAsync();
        Assert.Equal(LocalizationResourceManager.Instance["ItemPlaceUnavailable"], f.Editor.PlaceSearchMessage);
        Assert.True(f.Editor.ShowTitleInput);
        Assert.Equal(0, requests);
    }

    [Fact]
    public async Task Map_allows_retrying_an_empty_search_and_deduplicates_by_provider_id()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var place = Museum();
        Cache(f, place);
        var map = new MapViewModel(f.Session, f.Bootstrap, new(), f.Api, new(f.Session, f.Api), NullLogger<MapViewModel>.Instance);
        await map.EnsureLoadedAsync();
        var requests = 0;
        var external = place with { Id = Guid.Empty, Title = "Ramen Nube", Provider = "Google", ProviderPlaceId = "external" };
        f.Api.SearchPlaces = _ => Task.FromResult(ApiCallResult<IReadOnlyList<RecommendationDto>>.Success(
            ++requests == 1 ? [] : [external, external]));
        map.SearchText = "Ramen Nube";
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Equal(LocalizationResourceManager.Instance["MapSearchEmpty"], map.StatusMessage);
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Equal(external.SelectionKey, Assert.Single(map.VisibleNearbyRecommendations).SelectionKey);
        await map.SearchCommand.ExecuteAsync(null);
        Assert.Equal(2, requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_catalog_match_on_transfer_day_suppresses_external_details_and_saves_the_catalog_id(bool warm)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var place = Museum();
        if (warm) Cache(f, place);
        var requests = new List<PlaceAutocompleteRequest>();
        var details = 0;
        f.Api.Autocomplete = (_, request, _) =>
        {
            requests.Add(request);
            return Task.FromResult<IReadOnlyList<PlaceSuggestionDto>>([new($"yuku:{place.Id:N}", place.Title,
                place.Neighborhood, "YUKU", place.Id, place.Latitude, place.Longitude, "Tokyo")]);
        };
        f.Api.PlaceDetails = (_, _, _) => { details++; return Task.FromResult<RecommendationDto?>(null); };
        await f.Editor.InitializeManualAsync(Transfer, "afternoon");
        f.Editor.LocationName = "sakúra";
        await f.Editor.SearchPlaceSuggestionsAsync();
        if (warm) Assert.Empty(requests);
        else
        {
            var request = Assert.Single(requests);
            Assert.Equal(PlaceAutocompleteMode.Place, request.Mode);
            Assert.Equal("Tokyo", request.City);
            Assert.Equal(["Tokyo", "Kyoto"], request.Cities);
        }
        Assert.False(f.Editor.HasPlaceSearchMessage);
        var suggestion = Assert.Single(f.Editor.PlaceSuggestions);
        Assert.Equal("Tokyo", suggestion.City);
        Assert.Equal("YUKU", suggestion.Provider);
        await f.Editor.SelectPlaceAsync(suggestion);
        Assert.Equal(0, details);
        await f.Editor.SaveCommand.ExecuteAsync(null);
        var saved = Assert.Single(f.Writes).Request;
        Assert.Equal(place.Id, saved.RecommendationId);
        Assert.Null(saved.GooglePlaceId);
        Assert.Equal("Tokyo", saved.City);
        Assert.Equal(place.Latitude, saved.Latitude);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Opening_the_editor_from_the_map_keeps_the_correct_identity(bool catalog)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var place = Museum();
        if (!catalog) place = place with
        {
            Id = Guid.Empty, Provider = "Google", ProviderPlaceId = "external-test", Neighborhood = "Base B, Kyoto, Japan"
        };
        await f.Editor.InitializeAsync(place, Transfer);
        await f.Editor.SaveCommand.ExecuteAsync(null);
        var saved = Assert.Single(f.Writes).Request;
        Assert.Equal(catalog ? place.Id : (Guid?)null, saved.RecommendationId);
        Assert.Equal(catalog ? null : "external-test", saved.GooglePlaceId);
        Assert.Equal(catalog ? "Tokyo" : "Kyoto", saved.City);
    }

    [Fact]
    public async Task Denied_external_search_never_contacts_the_api_from_map_hotel_or_editor()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        await f.Session.SaveAsync(new(f.Session.CurrentUserId!.Value, "limited@example.test", "Test", false, "limited",
            f.Setup.TripId, AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder,
            Capabilities: new(true, false, true, false, false)));
        Cache(f, Museum());
        var calls = 0;
        f.Api.SearchPlaces = _ => { calls++; throw new InvalidOperationException(); };
        f.Api.Autocomplete = (_, _, _) => { calls++; throw new InvalidOperationException(); };
        var map = new MapViewModel(f.Session, f.Bootstrap, new(), f.Api, new(f.Session, f.Api), NullLogger<MapViewModel>.Instance);
        await map.EnsureLoadedAsync();
        map.SearchText = "Unlisted";
        await map.SearchCommand.ExecuteAsync(null);
        var hotels = Hotels(f);
        var segment = new BuilderSegmentViewModel { City = "Tokyo", HotelName = "Unlisted" };
        hotels.Segments.Add(segment);
        await hotels.SearchHotelSuggestionsAsync(segment);
        await f.Editor.InitializeManualAsync(Transfer, "morning");
        f.Editor.LocationName = "Unlisted";
        await f.Editor.SearchPlaceSuggestionsAsync();
        Assert.Equal(0, calls);
        Assert.True(f.Editor.ShowTitleInput);
        f.Editor.LocationName = "Sakura";
        await f.Editor.SearchPlaceSuggestionsAsync();
        Assert.Equal("YUKU", Assert.Single(f.Editor.PlaceSuggestions).Provider);
        Assert.False(f.Editor.HasPlaceSearchMessage);
    }

    [Fact]
    public async Task External_duplicates_keep_the_first_city_and_only_the_selected_place_requests_details()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var calls = new List<PlaceAutocompleteRequest>();
        var details = new List<PlaceDetailsRequest>();
        f.Api.Autocomplete = (_, request, _) =>
        {
            calls.Add(request);
            return Task.FromResult<IReadOnlyList<PlaceSuggestionDto>>(
                [new("same", "Ramen Nube", "Japan", City: "Kyoto"), new("same", "Duplicate", "Japan", City: "Tokyo")]);
        };
        f.Api.PlaceDetails = (_, request, _) =>
        {
            details.Add(request);
            return Task.FromResult<RecommendationDto?>(Museum() with
                { Id = Guid.Empty, Title = "Ramen Nube", Provider = "Google", ProviderPlaceId = "same" });
        };
        await f.Editor.InitializeManualAsync(Transfer, "afternoon");
        f.Editor.LocationName = "Ramen";
        await f.Editor.SearchPlaceSuggestionsAsync();
        Assert.Empty(details);
        var suggestion = Assert.Single(f.Editor.PlaceSuggestions);
        Assert.Equal("Google", suggestion.Provider);
        await f.Editor.SelectPlaceAsync(suggestion);
        Assert.Equal(Assert.Single(calls).SessionToken, Assert.Single(details).SessionToken);
        await f.Editor.SaveCommand.ExecuteAsync(null);
        var saved = Assert.Single(f.Writes).Request;
        Assert.Null(saved.RecommendationId);
        Assert.Equal("same", saved.GooglePlaceId);
        Assert.Equal("Kyoto", saved.City);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Late_suggestions_are_discarded_after_typing_or_changing_trip(bool switchTrip)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = new TaskCompletionSource<IReadOnlyList<PlaceSuggestionDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.Autocomplete = (_, _, _) => { started.SetResult(); return pending.Task; };
        await f.Editor.InitializeManualAsync(Transfer, "morning");
        f.Editor.LocationName = "old";
        var old = f.Editor.SearchPlaceSuggestionsAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (switchTrip)
            await f.Session.SaveAsync(new(f.Session.CurrentUserId!.Value, "next@example.test", "Test", false, "next",
                Guid.NewGuid(), AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder));
        else
        {
            Cache(f, Museum());
            f.Editor.LocationName = "Sakura";
            await f.Editor.SearchPlaceSuggestionsAsync();
        }
        pending.SetResult([new("old", "Old", "Japan")]);
        await old;
        if (switchTrip) Assert.Empty(f.Editor.PlaceSuggestions);
        else Assert.Equal("Museo Sakura", Assert.Single(f.Editor.PlaceSuggestions).Name);
        Assert.False(f.Editor.HasPlaceSearchMessage);
    }

    [Fact]
    public async Task Late_details_do_not_overwrite_a_manual_address()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        f.Api.Autocomplete = (_, _, _) => Task.FromResult<IReadOnlyList<PlaceSuggestionDto>>([new("old", "Old", "Japan")]);
        var pending = new TaskCompletionSource<RecommendationDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.PlaceDetails = (_, _, _) => { started.SetResult(); return pending.Task; };
        await f.Editor.InitializeManualAsync(Transfer, "morning");
        f.Editor.LocationName = "Ramen";
        await f.Editor.SearchPlaceSuggestionsAsync();
        var selecting = f.Editor.SelectPlaceAsync(Assert.Single(f.Editor.PlaceSuggestions));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        f.Editor.Address = "Manual";
        pending.SetResult(Museum());
        await selecting;
        Assert.Equal("Ramen", f.Editor.LocationName);
        Assert.Equal("Manual", f.Editor.Address);
        Assert.True(f.Editor.ShowTitleInput);
        Assert.False(f.Editor.HasPlaceSearchMessage);
    }

    [Theory]
    [InlineData("es", "manualmente")]
    [InlineData("en-US", "manually")]
    public async Task Empty_and_failed_search_leave_manual_entry_available(string culture, string expected)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(culture);
            await f.Editor.InitializeManualAsync(Transfer, "morning");
            f.Editor.LocationName = "manual";
            await f.Editor.SearchPlaceSuggestionsAsync();
            Assert.Contains(expected, f.Editor.PlaceSearchMessage);
            var empty = f.Editor.PlaceSearchMessage;
            f.Api.Autocomplete = (_, _, _) => throw new HttpRequestException();
            await f.Editor.SearchPlaceSuggestionsAsync();
            Assert.Contains(expected, f.Editor.PlaceSearchMessage);
            Assert.NotEqual(empty, f.Editor.PlaceSearchMessage);
            Assert.True(f.Editor.ShowTitleInput);
            f.Editor.TitleText = "Manual";
            f.Editor.Address = "Base A";
            await f.Editor.SaveCommand.ExecuteAsync(null);
            var saved = Assert.Single(f.Writes).Request;
            Assert.Null(saved.RecommendationId);
            Assert.Null(saved.GooglePlaceId);
            Assert.Equal("Base A", saved.Address);
        }
        finally { resources.SetCulture(previous); }
    }

    [Fact]
    public async Task Hotel_without_local_cache_accepts_yuku_identity_without_a_detail_call()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var hotels = Hotels(f);
        var segment = new BuilderSegmentViewModel { City = "Tokyo", HotelName = "Sakura" };
        hotels.Segments.Add(segment);
        var id = Guid.NewGuid();
        var details = 0;
        f.Api.Autocomplete = (_, _, _) => Task.FromResult<IReadOnlyList<PlaceSuggestionDto>>(
            [new($"yuku:{id:N}", "Sakura QA", "Tokyo", "YUKU", id, 35, 139, "Tokyo")]);
        f.Api.PlaceDetails = (_, _, _) => { details++; return Task.FromResult<RecommendationDto?>(null); };
        await hotels.SearchHotelSuggestionsAsync(segment);
        var request = Assert.Single(f.Api.HotelSearches);
        Assert.Equal(PlaceAutocompleteMode.Hotel, request.Mode);
        Assert.Equal("Tokyo", request.City);
        Assert.True(string.IsNullOrEmpty(hotels.StatusMessage));
        await hotels.SelectHotelAsync(segment, Assert.Single(segment.HotelSuggestions));
        Assert.Equal(0, details);
        Assert.Equal($"yuku:{id:N}", segment.HotelPlaceId);
        Assert.Equal("Sakura QA", segment.HotelName);
        Assert.Equal(35m, segment.HotelLatitude);
    }

    [Fact]
    public async Task Hotel_response_from_a_different_city_is_discarded()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var hotels = Hotels(f);
        var segment = new BuilderSegmentViewModel { City = "Tokyo", HotelName = "Sakura" };
        hotels.Segments.Add(segment);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = new TaskCompletionSource<IReadOnlyList<PlaceSuggestionDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.Autocomplete = (_, _, _) => { started.SetResult(); return pending.Task; };
        var search = hotels.SearchHotelSuggestionsAsync(segment);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        segment.City = "Kyoto";
        pending.SetResult([new("old", "Old", "Tokyo")]);
        await search;
        Assert.Empty(segment.HotelSuggestions);
        Assert.True(string.IsNullOrEmpty(hotels.StatusMessage));
    }
}
