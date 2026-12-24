using TravelCompanion.Shared;

namespace TravelCompanion.Shared.Tests;

public sealed class CatalogSearchTests
{
    [Theory]
    [InlineData("  Kioto  ", "kyoto")]
    [InlineData("Kyōto, Japan", "kyoto")]
    [InlineData("京都", "kyoto")]
    [InlineData("Tokio · Japón", "tokyo")]
    [InlineData("Tōkyō", "tokyo")]
    [InlineData("大阪", "osaka")]
    [InlineData("Nara", "nara")]
    public void City_aliases_and_accented_names_match_the_catalog_slug(string city, string expected) =>
        Assert.Equal(expected, CatalogSearch.CityKey(city));

    [Fact]
    public void Shared_ranker_normalizes_accents_and_requires_every_search_word()
    {
        var score = CatalogSearch.CreateFieldScorer("cafe kyoto");

        Assert.True(score("Café Central", "Kyoto food", "Specialty coffee") > 0);
        Assert.Equal(0, score("Café Central", "Tokyo food", "Specialty coffee"));
    }

    [Fact]
    public void Shared_ranker_prioritizes_title_over_metadata_and_description()
    {
        var score = CatalogSearch.CreateFieldScorer("temple");

        Assert.True(
            score("Temple garden", "Kyoto", "Historic site")
            > score("Garden", "Kyoto temple", "Historic site"));
        Assert.True(
            score("Garden", "Kyoto temple", "Historic site")
            > score("Garden", "Kyoto", "Historic temple site"));
    }
}
