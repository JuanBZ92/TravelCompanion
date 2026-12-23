using System.Text.Json;
using TravelCompanion.Mobile.Platforms.Android;

namespace TravelCompanion.Mobile.Tests;

public sealed class NativeMapStyleTests
{
    [Fact]
    public void StyleMapsTheSemanticPaletteToGeometryAndReadableLabels()
    {
        var rules = ReadRules(NativeMapStyle.Create(key => key));

        Assert.Equal("RevMapBase", rules[("all", "geometry")]);
        Assert.Equal("RevMapGreen", rules[("poi.park", "geometry")]);
        Assert.Equal("RevMapStreet", rules[("road", "geometry.fill")]);
        Assert.Equal("RevMapAvenue", rules[("road.arterial", "geometry.fill")]);
        Assert.Equal("RevMapPrimary", rules[("road.highway", "geometry.fill")]);
        Assert.Equal("RevMapRail", rules[("transit.line", "geometry")]);
        Assert.Equal("RevMapWater", rules[("water", "geometry")]);
        Assert.Equal("RevMapRiverText", rules[("water", "labels.text.fill")]);
        Assert.Equal("RevMapBase", rules.GetValueOrDefault(("water", "labels.text.stroke"),
            rules[("all", "labels.text.stroke")]));
        Assert.Equal("RevInk", rules[("all", "labels.text.fill")]);
        Assert.Equal("RevMapBase", rules[("all", "labels.text.stroke")]);
    }

    [Fact]
    public void ThemeSwitchReplacesEveryColorWithoutKeepingPreviousStyle()
    {
        var day = ReadRules(NativeMapStyle.Create(_ => "#E6DED0"));
        var night = ReadRules(NativeMapStyle.Create(_ => "#2B2826"));

        Assert.Equal(day.Keys, night.Keys);
        Assert.All(day.Values, value => Assert.Equal("#E6DED0", value));
        Assert.All(night.Values, value => Assert.Equal("#2B2826", value));
    }

    private static Dictionary<(string?, string?), string?> ReadRules(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray().ToDictionary(
            rule => (rule.TryGetProperty("featureType", out var feature) ? feature.GetString() : "all",
                rule.GetProperty("elementType").GetString()),
            rule => Assert.Single(rule.GetProperty("stylers").EnumerateArray()).GetProperty("color").GetString());
    }
}
