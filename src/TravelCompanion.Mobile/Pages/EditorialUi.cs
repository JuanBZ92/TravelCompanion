using Microsoft.Maui.Controls.Shapes;
using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Pages;

/// <summary>Shared editorial controls for travel pages. Interactive controls keep a 48 dp touch target.</summary>
internal static class EditorialUi
{
    public static Color Paper => Resource("RevBase");
    public static Color Surface => Resource("RevCard");
    public static Color Ink => Resource("RevInk");
    public static Color Muted => Resource("RevMuted");
    public static Color Accent => Resource("RevAction");
    public static Color Line => Resource("RevLine");
    public static Color Gold => Resource("RevAccent");
    public static string TextResource(string key) => LocalizationResourceManager.Instance[key];

    public static void SetSegmentSelected(Button button, bool selected)
    {
        // A local transparent value can mask the dynamic background on the next selection.
        button.SetDynamicResource(VisualElement.BackgroundColorProperty, selected ? "RevAction" : "RevSoft");
        button.SetDynamicResource(Microsoft.Maui.Controls.Button.TextColorProperty, selected ? "RevActionText" : "RevMuted");
        SemanticProperties.SetHint(button, selected ? TextResource("UxCurrentSection") : null);
    }

    public static Label Text(string text, double size = 17)
    {
        var label = new Label
        {
            Text = text, FontSize = size, FontFamily = size < 16 ? "Outfit" : "Newsreader",
            LineHeight = size < 16 ? 1.3 : 1.4, LineBreakMode = LineBreakMode.WordWrap
        };
        label.SetDynamicResource(Label.TextColorProperty, "RevMuted");
        return label;
    }

    public static Label Heading(string text, double size = 31,
        SemanticHeadingLevel level = SemanticHeadingLevel.Level1)
    {
        var label = Text(text, size);
        label.FontFamily = level == SemanticHeadingLevel.Level1 ? "OutfitExtraLight" : "Newsreader";
        label.TextTransform = level == SemanticHeadingLevel.Level1 ? TextTransform.Uppercase : TextTransform.None;
        label.LineHeight = 1.16;
        label.SetDynamicResource(Label.TextColorProperty, "RevInk");
        SemanticProperties.SetHeadingLevel(label, level);
        return label;
    }

    public static Grid CloseHeader(string title, Func<Task> close)
    {
        var header = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        var heading = Heading(title, 28);
        heading.VerticalOptions = LayoutOptions.Center;
        var button = Icon("rev_close.png", TextResource("UxClose"), close);
        button.SetAppTheme<ImageSource>(ImageButton.SourceProperty, "rev_close.png", "rev_close_night.png");
        header.Add(heading);
        header.Add(button, 1);
        return header;
    }

    public static Border Card(View content, double padding = 16)
    {
        var card = new Border
        {
            Content = content, Padding = padding, StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(22) }
        };
        card.SetDynamicResource(VisualElement.BackgroundColorProperty, "RevCard");
        card.SetDynamicResource(Border.StrokeProperty, "RevLineBrush");
        return card;
    }

    public static Button Button(string text, Func<Task> action, bool primary = false)
    {
        var button = new Button { Text = text };
        button.SetDynamicResource(VisualElement.StyleProperty, primary ? "RevPrimary" : "RevTextButton");
        button.Clicked += async (_, _) => await RunAsync(button, action);
        return button;
    }

    public static ImageButton Icon(string source, string description, Func<Task> action)
    {
        var button = new ImageButton
        {
            Source = source, WidthRequest = 48, HeightRequest = 48,
            MinimumHeightRequest = 48, MinimumWidthRequest = 48,
            Padding = 12, BackgroundColor = Colors.Transparent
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

    private static Color Resource(string key) =>
        RevampPalette.Get(key, Application.Current?.UserAppTheme ?? AppTheme.Light);
}
