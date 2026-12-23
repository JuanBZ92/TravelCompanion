using System.Xml.Linq;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services
{
    // Platform types needed to read the production palette in the headless test assembly.
    internal enum AppTheme { Light, Dark }
    internal sealed record SolidColorBrush(Color Color);
    internal sealed class Application
    {
        public Dictionary<string, object> Resources { get; } = [];
    }
}

namespace TravelCompanion.Mobile.Tests
{
    public sealed class ExpenseContrastTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Editor_uses_readable_primary_close_delete_and_toolbar_icons(bool night)
        {
            CheckIcon(ExpenseIcon.Save, night, "RevAction");
            foreach (var icon in new[] { ExpenseIcon.Close, ExpenseIcon.Delete, ExpenseIcon.Link,
                ExpenseIcon.Adjust, ExpenseIcon.Download })
                CheckIcon(icon, night, "RevBase");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Every_category_has_contrast_on_the_list_and_both_tile_states(bool night)
        {
            foreach (var category in Enum.GetValues<ExpenseCategory>())
            foreach (var surface in new[] { "RevBase", "RevCard", "RevSoft" })
                CheckIcon(ExpenseIcon.Category(category), night, surface);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Field_values_hints_and_category_text_have_readable_contrast(bool night)
        {
            foreach (var surface in new[] { "RevBase", "RevCard", "RevSoft" })
            {
                var background = Palette(surface, night);
                Assert.True(Contrast(Palette("RevInk", night), background) >= 4.5);
                Assert.True(Contrast(Palette("RevMuted", night), background) >= 4.5);
                Assert.True(Contrast(Palette("RevAccent", night), background) >= 3);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Day_selector_has_readable_text_in_both_states(bool night)
        {
            Assert.True(Contrast(Palette("RevActionText", night), Palette("RevAction", night)) >= 4.5);
            Assert.True(Contrast(Palette("RevInk", night), Palette("RevBase", night)) >= 4.5);
        }

        private static string Palette(string name, bool night) =>
            RevampPalette.Get(name, night ? AppTheme.Dark : AppTheme.Light).Value;

        private static void CheckIcon(ExpenseIcon icon, bool night, string surface)
        {
            var file = Path.ChangeExtension(night ? icon.Night : icon.Day, ".svg");
            using var stream = typeof(ExpenseContrastTests).Assembly.GetManifestResourceStream("ExpenseIcons." + file);
            Assert.NotNull(stream);
            var stroke = XDocument.Load(stream).Root?.Attribute("stroke")?.Value;
            Assert.NotNull(stroke);
            var contrast = Contrast(stroke, Palette(surface, night));
            Assert.True(contrast >= 3, $"{file} on {surface} has contrast {contrast:F2}");
        }

        private static double Contrast(string foreground, string background)
        {
            static double Linear(string hex)
            {
                var value = Convert.ToInt32(hex, 16) / 255d;
                return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
            }
            static double Luminance(string rgb) =>
                .2126 * Linear(rgb[1..3]) + .7152 * Linear(rgb[3..5]) + .0722 * Linear(rgb[5..7]);
            var a = Luminance(foreground);
            var b = Luminance(background);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }
    }
}
