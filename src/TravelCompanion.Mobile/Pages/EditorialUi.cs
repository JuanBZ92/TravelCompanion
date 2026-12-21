using Microsoft.Maui.Controls.Shapes;
using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Pages;

/// <summary>Outlined Bodoni wordmark and copper rule from the Kyoto 2.0 header.</summary>
public sealed class KyotoMasthead : Image
{
    public KyotoMasthead()
    {
        Source = "kyoto_wordmark.png";
        WidthRequest = 146;
        HeightRequest = 37;
        HorizontalOptions = LayoutOptions.Start;
        VerticalOptions = LayoutOptions.Center;
        SemanticProperties.SetDescription(this, "YUKU Japan");
    }
}

/// <summary>Shared editorial controls for travel pages. Interactive controls keep a 48 dp touch target.</summary>
internal static class EditorialUi
{
    public static Color Paper => Resource("KyotoLeaf", "#FFFAF2");
    public static Color Surface => Resource("KyotoPaper", "#F8F1E5");
    public static Color Ink => Resource("KyotoInk", "#412E24");
    public static Color Muted => Resource("KyotoSepia", "#705B4B");
    public static Color Accent => Resource("KyotoCedar", "#8C6250");
    public static Color Line => Resource("KyotoLine", "#DECEB7");
    public static Color Selection => Resource("KyotoLinen", "#EFE1CF");
    public static Color Gold => Resource("Gold", "#B8956A");
    public static string TextResource(string key) => LocalizationResourceManager.Instance[key];

    public static double MapSheetBodyHeight(double available, bool locked = false)
    {
        // The fixed handle, 48 dp actions and divider occupy 105 dp. Keep the
        // text scrollable and reserve at least half the viewport for the map.
        const int controls = 105;
        var sheet = Math.Min(locked ? 283 : 306, available * .46);
        return Math.Max(68, sheet - controls);
    }

    public static Label Text(string text, double size = 16) => new()
    {
        Style = (Style)Application.Current!.Resources["KyotoBody"],
        Text = text, FontSize = size, TextColor = Muted
    };

    public static Label Heading(string text, double size = 30,
        SemanticHeadingLevel level = SemanticHeadingLevel.Level1)
    {
        var label = Text(text, size);
        label.FontFamily = "serif";
        label.TextColor = Ink;
        SemanticProperties.SetHeadingLevel(label, level);
        return label;
    }

    public static Border Card(View content, double padding = 16) => new()
    {
        Content = content, Padding = padding, BackgroundColor = Surface, Stroke = Line,
        StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(16) }
    };

    public static Button Button(string text, Func<Task> action, bool primary = false)
    {
        var button = new Button
        {
            Text = text,
            Style = (Style)Application.Current!.Resources[primary ? "KyotoPrimary" : "KyotoTextAction"]
        };
        button.Clicked += async (_, _) => await RunAsync(button, action);
        return button;
    }

    public static ImageButton Icon(string source, string description, Func<Task> action)
    {
        var button = new ImageButton
        {
            Source = source, Style = (Style)Application.Current!.Resources["KyotoIcon"]
        };
        SemanticProperties.SetDescription(button, description);
        ToolTipProperties.SetText(button, description);
        button.Clicked += async (_, _) => await RunAsync(button, action);
        return button;
    }

    public static void RevealError(ScrollView scroll, Label message)
    {
        scroll.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), async () =>
        {
            if (scroll.Handler is null || message.Handler is null || string.IsNullOrWhiteSpace(message.Text)) return;
            try
            {
                await scroll.ScrollToAsync(message, ScrollToPosition.MakeVisible, true);
                if (message.Handler is not null) message.SetSemanticFocus();
            }
            catch (ObjectDisposedException) { }
        });
    }

    public static void RevealError(Label message)
    {
        message.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), () =>
        {
            if (message.Handler is not null && message.IsVisible && !string.IsNullOrWhiteSpace(message.Text))
                message.SetSemanticFocus();
        });
    }

    private static async Task RunAsync(VisualElement control, Func<Task> action)
    {
        if (!control.IsEnabled) return;
        control.IsEnabled = false;
        try { await action(); }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            ClientDiagnostics.Record("editorial_action_failed", exception: exception);
            await Shell.Current.DisplayAlertAsync(TextResource("UxActionFailedTitle"),
                TextResource("UxActionFailed"), TextResource("UxOk"));
        }
        finally { control.IsEnabled = true; }
    }

    private static Color Resource(string key, string fallback) =>
        Application.Current?.Resources.TryGetValue(key, out var value) == true && value is Color color
            ? color : Color.FromArgb(fallback);
}
