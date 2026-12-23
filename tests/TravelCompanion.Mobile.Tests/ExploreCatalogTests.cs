using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

public sealed class ExploreCatalogTests
{
    private static RecommendationDto Place(string title, string category, string city = "kyoto") =>
        new(Guid.NewGuid(), Guid.NewGuid(), title, category, "Gion", "Patio", [], "", 35, 135,
            60, null, null, ContentAccessLevel.Free, [], null) { CitySlug = city };

    [Fact]
    public void Locked_entries_ignore_all_payload_even_if_the_source_supplies_details()
    {
        var hidden = Place("Hidden", "ramen");
        var tea = Place("Sencha", "Café");
        var preview = new FreeMapPreviewDto(DateTimeOffset.UtcNow, new("kyoto", "Kyoto", 35, 135, 0, 0), null, 1, 1,
            [new("opaque", 35, 135, FreeMapMarkerAccess.Locked, hidden),
             new("open", 35, 135, FreeMapMarkerAccess.Unlocked, tea)]);
        var saved = new HashSet<Guid> { tea.Id, hidden.Id };
        var rows = ExploreCatalog.Preview(preview, "kyoto", saved);
        Assert.Empty(ExploreCatalog.Preview(preview, "osaka", saved));
        Assert.Null(rows[0].Place);
        Assert.Null(rows[0].Marker);
        Assert.False(rows[0].Saved);
        Assert.DoesNotContain("Hidden", rows[0].AccessibleName);
        Assert.Empty(ExploreCatalog.Filter(rows, ExploreFilter.All, "Hidden"));
        Assert.Empty(ExploreCatalog.Filter(rows, ExploreFilter.Food, ""));
        foreach (var filter in new[] { ExploreFilter.Free, ExploreFilter.Saved, ExploreFilter.Tea })
            Assert.Same(rows[1], Assert.Single(ExploreCatalog.Filter(rows, filter, "")));
        Assert.Equal(2, Assert.Single(ExploreCatalog.Filter(rows, ExploreFilter.All, "cafe")).Number);
    }

    [Fact]
    public void Nearby_categories_match_explore_including_tags_and_refined_types()
    {
        var tea = Place("Gion", "Food") with { Tags = ["matcha"] };
        var culture = Place("Nijo", "Other") with { RefinedType = "Museo" };
        var food = Place("Ramen", "Comida");
        var rows = ExploreCatalog.Paid([tea, culture, food], "kyoto", new HashSet<Guid>());
        foreach (var row in rows)
            Assert.Same(row, Assert.Single(ExploreCatalog.Filter(rows, ExploreCatalog.Category(row.Place!), "")));
    }

    [Fact]
    public void City_order_and_identity_are_shared_between_map_list_filters_and_selection()
    {
        var restaurant = Place("Gyoza", "Food");
        var museum = Place("Gion", "Museo");
        var third = Place("Tempura", "Food", "Tokyo");
        RecommendationDto[] all = [restaurant, third, museum, restaurant];
        var cities = ExploreCatalog.Cities(all);
        Assert.Equal(["tokyo", "kyoto"], cities.Select(c => c.Slug));
        Assert.Equal(2, cities[1].Count);
        var rows = ExploreCatalog.Paid(all, ExploreCatalog.Slug("Kioto"), new HashSet<Guid> { museum.Id });
        Assert.Equal([1, 2], rows.Select(r => r.Number));
        Assert.Same(rows[1], Assert.Single(ExploreCatalog.Filter(rows, ExploreFilter.Walk, "")));
        Assert.Same(rows[0], Assert.Single(ExploreCatalog.Filter(rows, ExploreFilter.Food, "Gyoza")));
        Assert.Equal(museum.Id, Assert.Single(ExploreCatalog.Filter(rows, ExploreFilter.Saved, "")).Place!.Id);
        Assert.Empty(ExploreCatalog.Filter(rows, ExploreFilter.All, "Tempura"));
        Assert.Equal("京都", cities[1].Japanese);
    }

    [Theory]
    [InlineData("京都", "kyoto")]
    [InlineData(" Ōsaka ", "osaka")]
    [InlineData("Tokio", "tokyo")]
    [InlineData("Kyōto, Japan", "kyoto")]
    public void Canonical_city_is_independent_of_ui_culture(string name, string expected) =>
        Assert.Equal(expected, ExploreCatalog.Slug(name));

    [Fact]
    public void Google_places_are_not_mixed_into_the_editorial_collection()
    {
        var provider = Place("Provider", "Hotel") with { Id = Guid.Empty, Provider = "Google", ProviderPlaceId = "id" };
        Assert.Empty(ExploreCatalog.Cities([provider]));
        Assert.Empty(ExploreCatalog.Paid([provider], "kyoto", new HashSet<Guid>()));
        Assert.False(Assert.Single(ExploreCatalog.Paid([provider], "kyoto", new HashSet<Guid>(), external: true)).CanSave);
    }
}
