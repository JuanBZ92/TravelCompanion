namespace TravelCompanion.Mobile.Services;

/// <summary>Semantic colors shared by XAML, code-created controls and the native maps.</summary>
internal static class RevampPalette
{
    private static readonly Dictionary<string, (Color Day, Color Night)> Colors = new()
    {
        ["RevBase"] = Pair("#F1ECE3", "#262422"),
        ["RevCard"] = Pair("#FBF8F2", "#33302D"),
        ["RevSoft"] = Pair("#E6DED0", "#3E3A36"),
        ["RevSelected"] = Pair("#FCFAF5", "#57514A"),
        ["RevInk"] = Pair("#14130F", "#F4EDE3"),
        ["RevMuted"] = Pair("#5E584C", "#B8B0A3"),
        ["RevLine"] = Pair("#D3CBBD", "#4A4540"),
        ["RevAccent"] = Pair("#8A6532", "#CFB077"),
        ["RevAction"] = Pair("#1A1813", "#CFB077"),
        ["RevActionText"] = Pair("#F4EDE3", "#14130F"),
        ["RevReady"] = Pair("#4F6B49", "#9CBC96"),
        ["RevMapBase"] = Pair("#E6DED0", "#2B2826"),
        ["RevMapGreen"] = Pair("#C6CFA9", "#3A4632"),
        ["RevMapWater"] = Pair("#A9C6CF", "#35525E"),
        ["RevMapStreet"] = Pair("#F6F1E8", "#403C38"),
        ["RevMapAvenue"] = Pair("#FFFFFF", "#59524B"),
        ["RevMapRail"] = Pair("#A89A82", "#7A6F61"),
        ["RevMapPrimary"] = Pair("#F2DDB0", "#6B5F4C"),
        ["RevMapRiverText"] = Pair("#2F5563", "#A9CBD6"),
        ["RevCream"] = Pair("#F5EEE4"),
        ["RevCreamSoft"] = Pair("#D9D0C3"),
        ["RevNight"] = Pair("#262422"),
        ["RevGold"] = Pair("#CFB077"),
        ["RevBlack"] = Pair("#15130F"),
    };

    private static (Color, Color) Pair(string day, string? night = null) =>
        (Color.FromArgb(day), Color.FromArgb(night ?? day));

    public static Color Get(string key, AppTheme theme) =>
        theme == AppTheme.Dark ? Colors[key].Night : Colors[key].Day;

    public static void Apply(Application app, AppTheme theme)
    {
        foreach (var key in Colors.Keys)
        {
            var value = Get(key, theme);
            if (app.Resources.TryGetValue(key, out var old) && value.Equals(old)) continue;
            app.Resources[key] = value;
            if (key is "RevLine" or "RevAccent" or "RevAction" or "RevActionText" or "RevSoft")
                app.Resources[key + "Brush"] = new SolidColorBrush(value);
        }
        app.Resources["RevError"] = Color.FromArgb(theme == AppTheme.Dark ? "#FFA699" : "#973E35");
    }
}
