using System.Xml.Linq;
using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Tests;

public sealed class DayStripThemeTests
{
    [Fact]
    public void Date_button_owns_both_colors_without_conflicting_template_triggers()
    {
        using var stream = typeof(DayStripThemeTests).Assembly.GetManifestResourceStream("SchedulePage.xaml");
        Assert.NotNull(stream);
        var page = XDocument.Load(stream);
        XNamespace maui = "http://schemas.microsoft.com/dotnet/2021/maui";
        XNamespace x = "http://schemas.microsoft.com/winfx/2009/xaml";
        var strip = page.Descendants(maui + "CollectionView").Single(v => (string?)v.Attribute(x + "Name") == "DayStrip");
        var button = strip.Descendants().Single(element => element.Name.LocalName == "ScheduleDayButton");
        Assert.Equal("{Binding IsSelected}", (string?)button.Attribute("IsDaySelected"));
        var style = page.Descendants(maui + "Style").Single(s =>
            (string?)button.Attribute("Style") == "{StaticResource " + s.Attribute(x + "Key")?.Value + "}");

        Assert.Null(style.Attribute("BasedOn"));
        Assert.DoesNotContain(style.Descendants(maui + "Setter").Concat(button.Descendants(maui + "Setter")),
            s => (string?)s.Attribute("Property") is "TextColor" or "BackgroundColor");
        Assert.Null(button.Attribute("TextColor"));
        Assert.Null(button.Attribute("BackgroundColor"));
    }

    [Fact]
    public void Changing_the_palette_keeps_selected_text_distinct_from_regular_text_in_both_directions()
    {
        var app = new Application();
        foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light, AppTheme.Dark })
        {
            RevampPalette.Apply(app, theme);
            Assert.Equal(RevampPalette.Get("RevActionText", theme), app.Resources["RevActionText"]);
            Assert.NotEqual(app.Resources["RevInk"], app.Resources["RevActionText"]);
        }
    }
}
