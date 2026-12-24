using System.ComponentModel;
using Microsoft.Maui.Controls.Shapes;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using ShapePath = Microsoft.Maui.Controls.Shapes.Path;

namespace TravelCompanion.Mobile.Pages;

public partial class VisitTimeSheet : ContentView
{
    private ItineraryItemEditorViewModel? _editor;
    private Action? _dismissReceipt;
    internal VisitReceipt? Receipt { get; }
    private static string Text(string key) => LocalizationResourceManager.Instance[key];

    public VisitTimeSheet()
    {
        InitializeComponent();
        for (var i = 0; i < 5; i++)
            Progress.Add(new BoxView { BackgroundColor = Colors.Transparent, WidthRequest = 31, HeightRequest = 4, CornerRadius = 2 });
        Loaded += (_, _) => Observe(BindingContext as ItineraryItemEditorViewModel);
        Unloaded += (_, _) => Observe(null);
        BindingContextChanged += (_, _) =>
        {
            if (IsLoaded) Observe(BindingContext as ItineraryItemEditorViewModel);
        };
        SizeChanged += (_, _) =>
        {
            var narrow = Width <= 350;
            Panel.Padding = narrow ? new Thickness(13, 10, 13, 16) : new Thickness(20, 10, 20, 18);
            PlaceHeader.Padding = narrow ? new Thickness(13, 16) : new Thickness(20, 20, 20, 17);
            Prompt.FontSize = narrow ? 25 : 28;
            Options.ColumnSpacing = Additional.ColumnSpacing = narrow ? 5 : 8;
            UpdateHeight();
        };
        Body.Content.SizeChanged += (_, _) => UpdateHeight();
        Error.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsVisible) && Error.IsVisible)
                EditorialUi.RevealError(Body, Error);
        };
    }

    internal VisitTimeSheet(VisitReceipt receipt, Action dismiss) : this()
    {
        Receipt = receipt;
        _dismissReceipt = dismiss;
        BindingContext = null;
        Wizard.IsVisible = false;
        Success.IsVisible = true;
        Summary.Text = receipt.Summary;
        ShowPlace(receipt.Heading);
    }

    private void Observe(ItineraryItemEditorViewModel? editor)
    {
        if (_editor == editor) return;
        if (_editor != null) _editor.PropertyChanged -= OnEditorChanged;
        _editor = editor;
        if (editor == null) return;
        editor.PropertyChanged += OnEditorChanged;
        ShowPlace(editor.Heading);
        RenderChoices(editor);
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ItineraryItemEditorViewModel editor || editor != _editor) return;
        if (e.PropertyName == nameof(editor.Heading)) ShowPlace(editor.Heading);
        if (e.PropertyName == nameof(editor.DisplayChoices)) RenderChoices(editor);
        if (e.PropertyName == nameof(editor.ShowTimeFields) && editor.ShowTimeFields)
            Dispatcher.Dispatch(() => _ = Body.ScrollToAsync(0, Body.Content.Height, false));
    }

    private void ShowPlace(VisitHeading place)
    {
        Locality.Text = place.Location;
        Locality.IsVisible = !string.IsNullOrWhiteSpace(place.Location);
        PlaceName.Text = place.Name;
        Metadata.Text = string.IsNullOrWhiteSpace(place.Category) ? place.Duration : $"{place.Category} · {place.Duration}";
        Cup.IsVisible = place.Kind == ExploreFilter.Tea;
        Dining.IsVisible = place.Kind == ExploreFilter.Food;
        Pin.IsVisible = !Cup.IsVisible && !Dining.IsVisible;
    }

    private void RenderChoices(ItineraryItemEditorViewModel editor)
    {
        for (var i = 0; i < Progress.Count; i++)
            ((BoxView)Progress[i]).SetDynamicResource(BoxView.ColorProperty, i <= (int)editor.Step ? "RevAccent" : "RevLine");
        SemanticProperties.SetDescription(Progress, string.Format(Text("VisitStepProgress"), (int)editor.Step + 1));
        Hint.IsVisible = !string.IsNullOrWhiteSpace(editor.GuideCopy);
        var columns = editor.Step switch
        {
            VisitStep.Period or VisitStep.Booking => 2,
            VisitStep.Review => 1,
            _ => 3
        };
        Fill(Options, editor.DisplayChoices, columns, editor);
        Fill(Additional, editor.ExtraDays, 2, editor);
        Flexible.IsVisible = editor.FlexibleChoice != null;
        var picked = editor.FlexibleChoice?.Picked == true;
        Flexible.SetDynamicResource(BackgroundColorProperty, picked ? "RevAction" : "RevCard");
        Flexible.SetDynamicResource(Button.TextColorProperty, picked ? "RevActionText" : "RevInk");
        Flexible.SetDynamicResource(Button.BorderColorProperty, picked ? "RevAction" : "RevLine");
        if (Body.ScrollY > 0) _ = Body.ScrollToAsync(0, 0, false);
    }

    // Keep the tap target a native button even for multi-line cards. The content sets
    // the row height so a longer city, larger font or translated label can wrap.
    private static void Fill(Grid grid, IReadOnlyList<VisitChoice> choices, int columns, ItineraryItemEditorViewModel editor)
    {
        grid.Clear();
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();
        grid.IsVisible = choices.Count > 0;
        if (!grid.IsVisible) return;
        columns = Math.Min(choices.Count, columns);
        for (var i = 0; i < columns; i++) grid.ColumnDefinitions.Add(new(GridLength.Star));
        grid.RowSpacing = editor.IsReview ? 0 : 8;
        for (var i = 0; i < choices.Count; i++)
        {
            if (i % columns == 0) grid.RowDefinitions.Add(new(GridLength.Auto));
            var choice = choices[i];
            var content = choice.Edit.HasValue ? ReviewRow(choice) : Option(choice);
            content.InputTransparent = true;
            AutomationProperties.SetExcludedWithChildren(content, true);
            var button = new Button
            {
                BackgroundColor = Colors.Transparent, BorderWidth = 0, MinimumHeightRequest = 48,
                MinimumWidthRequest = 48, Padding = 0, CornerRadius = choice.Edit.HasValue ? 0 : 18,
                Command = editor.ChooseVisitCommand, CommandParameter = choice
            };
            var description = choice.Edit.HasValue
                ? string.Format(Text("VisitChangeChoice"), choice.Detail, choice.Label)
                : string.Join(", ", new[] { choice.Label, choice.Detail,
                    choice.Picked ? Text("VisitPicked") : choice.Suggested ? Text("VisitSuggested") : null }
                    .Where(part => !string.IsNullOrWhiteSpace(part)));
            SemanticProperties.SetDescription(button, description);
            grid.Add(new Grid { Children = { content, button } }, i % columns, i / columns);
        }
    }

    private static Label Caption(string text, double size, string color, string font = "Outfit")
    {
        var label = EditorialUi.Text(text, size);
        label.FontFamily = font;
        label.HorizontalTextAlignment = TextAlignment.Center;
        label.LineHeight = 1.12;
        label.SetDynamicResource(Label.TextColorProperty, color);
        return label;
    }

    private static View Option(VisitChoice choice)
    {
        var ink = choice.Picked ? "RevActionText" : "RevInk";
        var star = choice.Suggested && !choice.Picked;
        var stack = new VerticalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };
        if (choice.Day.HasValue)
        {
            stack.Add(Caption(choice.Weekday, 15, ink));
            stack.Add(Caption(choice.DayNumber, 28, ink, "Newsreader"));
        }
        else
        {
            if (choice.Period is { } moment) stack.Add(MomentIcon(moment, choice.Picked));
            stack.Add(Caption(choice.Label, 15, ink));
        }
        if (!string.IsNullOrWhiteSpace(choice.Detail))
            stack.Add(Caption(choice.Detail, 12, choice.Picked ? ink : star ? "RevAccent" : "RevMuted",
                star ? "OutfitMedium" : "Outfit"));
        var card = EditorialUi.Card(stack, 0);
        card.Padding = new Thickness(4, 12);
        card.StrokeShape = new RoundRectangle { CornerRadius = 18 };
        card.SetDynamicResource(BackgroundColorProperty, choice.Picked ? "RevAction" : star ? "RevSoft" : "RevCard");
        card.SetDynamicResource(Border.StrokeProperty, choice.Picked ? "RevActionBrush" : star ? "RevAccentBrush" : "RevLineBrush");
        return card;
    }

    private static ShapePath MomentIcon(string moment, bool picked)
    {
        var data = moment switch
        {
            "morning" => "M2 19h20M6 16a6 6 0 0 1 12 0M12 2v4M3 8l2 2m16-2-2 2M2 16h1m19 0h-1",
            "midday" => "M17 12a5 5 0 1 1-10 0a5 5 0 1 1 10 0ZM12 1v3m0 16v3M1 12h3m16 0h3M4 4l2 2m12 12 2 2M4 20l2-2M18 6l2-2",
            "afternoon" => "M2 18h20M7 21h10M6 15a6 6 0 0 1 12 0M12 2v4M4 6l2 2m14-2-2 2M2 15h1m19 0h-1",
            _ => "M20 15a9 9 0 0 1-11-11a9 9 0 1 0 11 11Z"
        };
        var icon = new ShapePath
        {
            Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(data)!,
            WidthRequest = 24, HeightRequest = 24, StrokeThickness = 1.6,
            StrokeLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            HorizontalOptions = LayoutOptions.Center
        };
        icon.SetDynamicResource(Shape.StrokeProperty, picked ? "RevActionTextBrush" : "RevAccentBrush");
        return icon;
    }

    private static View ReviewRow(VisitChoice choice)
    {
        var row = new Grid
        {
            ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(16)],
            RowDefinitions = [new(GridLength.Star), new(1)], ColumnSpacing = 8, MinimumHeightRequest = 49
        };
        var name = Caption(choice.Detail!, 14, "RevMuted");
        var value = Caption(choice.Label, 15, "RevInk", "OutfitMedium");
        value.HorizontalTextAlignment = TextAlignment.End;
        name.VerticalOptions = value.VerticalOptions = LayoutOptions.Center;
        var chevron = new Image { WidthRequest = 16, HeightRequest = 16 };
        chevron.SetAppTheme<ImageSource>(Image.SourceProperty, "rev_chevron.png", "rev_chevron_night.png");
        row.Add(name);
        row.Add(value, 1);
        row.Add(chevron, 2);
        var rule = new BoxView { BackgroundColor = Colors.Transparent };
        rule.SetDynamicResource(BoxView.ColorProperty, "RevLine");
        row.Add(rule, 0, 1);
        Grid.SetColumnSpan(rule, 3);
        return row;
    }

    private void OnClose(object? sender, EventArgs e)
    {
        if (_dismissReceipt != null) _dismissReceipt();
        else if (_editor != null && !Saving) _editor.CancelCommand.Execute(null);
    }

    private void OnBack(object? sender, EventArgs e)
    {
        if (!TryBack()) OnClose(sender, e);
    }

    private bool Saving => _editor is { IsBusy: true, Step: VisitStep.Review };

    public bool TryBack()
    {
        if (_editor is not { } editor) return false;
        if (editor.IsBusy) return Saving;
        if (!editor.CanGoBack) return false;
        editor.PreviousVisitStep();
        return true;
    }

    private void UpdateHeight()
    {
        if (Height <= 48 || Body.Content.Height <= 0) return;
        var height = Math.Min(Height - 24, Math.Ceiling(Body.Content.Height));
        if (Math.Abs(Sheet.HeightRequest - height) >= 1) Sheet.HeightRequest = height;
    }
}
