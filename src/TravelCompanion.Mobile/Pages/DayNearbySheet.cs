using Microsoft.Maui.Controls.Shapes;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using static TravelCompanion.Mobile.Pages.EditorialUi;

namespace TravelCompanion.Mobile.Pages;

internal sealed partial class DayNearbySheet : Grid
{
    private readonly DayMapPanel _map;
    private readonly ScheduleViewModel _model;
    private readonly AuthSessionService _session = MauiProgram.Services.GetRequiredService<AuthSessionService>();
    internal DayNearbySelection Selection { get; private set; }
    private readonly Grid _body = new()
    {
        Padding = new Thickness(22, 8, 22, 0), RowSpacing = 3,
        RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) }
    };
    private readonly HorizontalStackLayout _filters = new() { Spacing = 6, Padding = new Thickness(12, 0) };
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Func<DayNearbyResult, DayNearbyPlace, Task> _add;
    private readonly Action _close;
    private DayNearbyResult? _result;
    private ContentView? _cards;
    private bool _loading;

    internal DayNearbySheet(DayMapPanel map, ScheduleViewModel model, DayNearbySelection selection, Action close,
        Func<DayNearbyResult, DayNearbyPlace, Task> add)
    {
        _map = map;
        _model = model;
        Selection = selection;
        _close = close;
        _add = add;
        ZIndex = 2;
        InputTransparent = true;
        CascadeInputTransparent = false;
        RowDefinitions = new RowDefinitionCollection(new RowDefinition(new GridLength(42, GridUnitType.Star)),
            new RowDefinition(new GridLength(58, GridUnitType.Star)));
        this.Add(new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal, Content = _filters,
            VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 10, 0, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never
        });
        var panel = new Border
        {
            StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(26, 26, 0, 0) },
            Content = _body
        };
        panel.SetDynamicResource(BackgroundColorProperty, "RevBase");
        this.Add(panel, 0, 1);
        _map.NearbyInvalidated += OnInvalidated;
        _map.SuggestionsOverlapped += OnSuggestionsOverlapped;
    }

    private void OnSuggestionsOverlapped(DayNearbyResult result, DayNearbyPlace[] rows, int selected)
    {
        if (!Current(result) || _loading) return;
        CloseMapCards();
        var list = _body.Children.OfType<CollectionView>().FirstOrDefault();
        if (list == null) return;
        _cards = new ContentView();
        _cards.Content = MapPlaceCards.Create(rows, selected, row => row.Place.Title,
            row => row.Place.Neighborhood, row => Current(result)
                ? _map.OpenSuggestionAsync(result, row) : Task.CompletedTask, CloseMapCards);
        list.IsVisible = false;
        _body.Add(_cards, 0, 1);
    }

    private void CloseMapCards()
    {
        if (_cards is null) return;
        _body.Children.Remove(_cards);
        _cards = null;
        if (_body.Children.OfType<CollectionView>().FirstOrDefault() is { } list) list.IsVisible = true;
    }

    private void OnInvalidated(object? sender, EventArgs e)
    {
        _close();
    }

    internal void Stop()
    {
        _map.NearbyInvalidated -= OnInvalidated;
        _map.SuggestionsOverlapped -= OnSuggestionsOverlapped;
        _lifetime.Cancel();
        _lifetime.Dispose();
        _result = null;
    }

    internal async Task LoadAsync(bool retry = false)
    {
        if (_loading || _lifetime.IsCancellationRequested) return;
        _loading = true;
        _result = null;
        Render();
        try
        {
            var result = await _map.LoadNearbyAsync(Selection.Gap, _lifetime.Token, retry);
            if (_lifetime.IsCancellationRequested) return;
            if (result is null || !_map.IsNearbyCurrent(result)) { _close(); return; }
            _result = result;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            ClientDiagnostics.Record("nearby_load_failed", exception: ex);
        }
        finally
        {
            _loading = false;
            if (!_lifetime.IsCancellationRequested) Render();
        }
    }

    private bool Current(DayNearbyResult result) => ReferenceEquals(result, _result) && _map.IsNearbyCurrent(result);

    private void Render()
    {
        _search?.Cancel();
        SetSearchFocused(false);
        _cards = null;
        _body.Clear();
        _filters.Clear();
        var result = _result;
        var title = result?.Gap is not null && !_session.IsFreeMapPreview ? TextResource("VisitAcrossJapan")
            : result?.City is { Length: > 0 } city ? string.Format(TextResource("DayMapInCity"), city)
            : TextResource(result?.AlongRoute == true ? "DayMapNearby" : "DayMapNearbyStop");
        var heading = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center };

        heading.Add(Heading(Selection.Gap?.Label ?? title, 23, SemanticHeadingLevel.Level2));
        var exit = Icon("rev_close.png", TextResource("AssistantClose"), () => { _close(); return Task.CompletedTask; });
        exit.SetAppTheme<ImageSource>(ImageButton.SourceProperty, "rev_close.png", "rev_close_night.png");
        var header = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
        header.Add(heading);
        if (result != null && Selection.Gap is { } gap)
            header.Add(new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { Text(gap.Range, 14) } }, 1);
        else header.Add(exit, 1);
        _body.Add(header);
        if (_loading)
        {
            _map.UpdateSuggestions([]);
            var spinner = new ActivityIndicator { IsRunning = true, HeightRequest = 32, WidthRequest = 32 };
            spinner.SetDynamicResource(ActivityIndicator.ColorProperty, "RevAccent");
            _body.Add(spinner, 0, 1);
            return;
        }
        if (result is null)
        {
            var error = new VerticalStackLayout();
            error.Add(Text(TextResource("UxActionFailed"), 15));
            error.Add(Button(TextResource("UxRetry"), () => LoadAsync(true)));
            _body.Add(error, 0, 1);
            return;
        }
        var scope = Chip(title + "  ×", () => { _close(); return Task.CompletedTask; }, true);
        scope.SetAppTheme<ImageSource>(Microsoft.Maui.Controls.Button.ImageSourceProperty, "rev_map_pin_night.png", "rev_map_pin.png");
        SemanticProperties.SetDescription(scope, $"{TextResource("AssistantClose")} · {title}");
        _filters.Add(scope);
        foreach (var filter in new[] { ExploreFilter.Food, ExploreFilter.Tea, ExploreFilter.Walk })
            _filters.Add(Chip(TextResource("Explore" + filter), () =>
            {
                if (Current(result))
                {
                    Selection = Selection with
                    {
                        Filter = Selection.Filter == filter ? ExploreFilter.All : filter, FirstVisiblePlace = null
                    };
                    Render();
                }
                return Task.CompletedTask;
            }, Selection.Filter == filter));

        if (_map.CanRoute)
            _filters.Add(Chip(ModeTitle(_map.Mode) + "  ⌄", () => ChooseModeAsync(result), false));

        var places = result.Search(Selection.Filter, Selection.Query);
        var summary = ExploreCatalog.CountText(places.Count);
        if (result.Offline) summary += " · " + TextResource("RevNearbyOffline");
        if (result.Gap is null) heading.Add(Text(summary, 13));
        _map.UpdateSuggestions(places);
        var footer = new VerticalStackLayout { Spacing = 3, Padding = new Thickness(0, 4, 0, 16) };
        if (places.Count == 0 && result.Gap is null)
        {
            var reason = result.Places.Count > 0 ? "RevNearbyNoHits"
                : result.City is not null ? "DayMapCityEmpty" : "RevNearbyNoData";
            footer.Add(Text(TextResource(reason), 15));
        }
        if (result is { Places.Count: 0, Offline: false, Gap: { } emptyGap } && _model.CanEditSelectedDay && !_session.IsFreeMapPreview)
            footer.Add(Button(TextResource("UXAuditAddPersonalPlan"), () => Current(result)
                ? _model.AddPersonalPlanInGapAsync(emptyGap) : Task.CompletedTask));
        if (result.Places.Count == 0 || result.Offline)
            footer.Add(Button(TextResource("UxRetry"), () => LoadAsync(true)));
        if (TripExtras.For(_session).Assistant && _session.CanUseAssistant)
        {
            var ask = Button(TextResource("RevNearbyAsk"), () => Current(result)
                ? _model.OpenNearbyAssistantAsync(Selection.Gap) : Task.CompletedTask);
            ask.SetDynamicResource(BackgroundColorProperty, "RevCard");
            ask.SetAppTheme<ImageSource>(Microsoft.Maui.Controls.Button.ImageSourceProperty, "rev_arrow.png", "rev_arrow_night.png");
            ask.ContentLayout = new Microsoft.Maui.Controls.Button.ButtonContentLayout(
                Microsoft.Maui.Controls.Button.ButtonContentLayout.ImagePosition.Right, 12);
            ask.TextTransform = TextTransform.None;
            ask.FontFamily = "Newsreader";
            ask.FontSize = 17;
            ask.CharacterSpacing = 0;
            footer.Add(ask);
        }
        if (places.Count == 0 && result.Gap is null)
        {
            _body.Add(new ScrollView { Content = footer }, 0, 1);
            return;
        }

        var list = new CollectionView
        {
            SelectionMode = SelectionMode.None, ItemsSource = places,
            ItemTemplate = new DataTemplate(() => PlaceRow(result)), Footer = footer
        };
        if (result.Gap is not null) AddActivitySearch(result, header, list);
        // Restore by place, not index: the eligible list may change while viewing a detail.
        if (Selection.FirstVisiblePlace is { } anchor && places.FirstOrDefault(p => p.Place.Id == anchor) is { } first)
            list.Loaded += (_, _) => list.ScrollTo(first, position: ScrollToPosition.Start, animate: false);
        list.Scrolled += (_, args) =>
        {
            var index = args.FirstVisibleItemIndex;
            if (list.Parent != _body || list.ItemsSource is not IReadOnlyList<DayNearbyPlace> current
                || index < 0 || index >= current.Count) return;
            var id = current[index].Place.Id;
            if (Selection.FirstVisiblePlace != id) Selection = Selection with { FirstVisiblePlace = id };
        };
        _body.Add(list, 0, 1);
    }

    private Grid PlaceRow(DayNearbyResult result)
    {
        var row = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            RowDefinitions = { new(GridLength.Auto), new(1) },
            Padding = new Thickness(0, 3), ColumnSpacing = 6, RowSpacing = 3
        };
        var detail = Button("", () => row.BindingContext is DayNearbyPlace entry && Current(result)
            ? _map.OpenSuggestionAsync(result, entry) : Task.CompletedTask);
        row.Add(detail);
        var title = Heading("", 19, SemanticHeadingLevel.Level3);
        var meta = Text("", 13);
        var info = new VerticalStackLayout { InputTransparent = true, VerticalOptions = LayoutOptions.Center };
        info.Add(title);
        info.Add(meta);
        row.Add(info);
        var divider = new BoxView { HeightRequest = 1 };
        divider.SetDynamicResource(BoxView.ColorProperty, "RevLine");
        Grid.SetColumnSpan(divider, 2);
        row.Add(divider, 0, 1);
        ImageButton? plus = null;
        if (_model.CanEditSelectedDay)
        {
            plus = Icon("rev_plus.png", "", () => row.BindingContext is DayNearbyPlace entry
                && Current(result) && _model.CanEditSelectedDay ? _add(result, entry) : Task.CompletedTask);
            plus.SetAppTheme<ImageSource>(ImageButton.SourceProperty, "rev_plus.png", "rev_plus_night.png");
            plus.SetDynamicResource(BackgroundColorProperty, "RevSoft");
            plus.CornerRadius = 24;
            row.Add(plus, 1);
        }
        row.BindingContextChanged += (_, _) =>
        {
            if (row.BindingContext is not DayNearbyPlace entry) return;
            var place = entry.Place;
            title.Text = place.Title;
            var distance = entry.DistanceMeters is { } meters ? string.Format(LocalizationResourceManager.Instance.CurrentCulture,
                TextResource(result.AlongRoute ? "RevNearbyDistance" : "RevStopDistance"), meters) : null;
            var filter = entry.Category;
            var category = filter == ExploreFilter.All ? place.Category : TextResource("Explore" + filter);
            var city = result.Gap is null ? null : place.Neighborhood.Split(',')[0].Trim();
            meta.Text = string.Join("  ·  ", new[] { city, category, distance,
                place.SuggestedDurationMinutes > 0 ? $"{place.SuggestedDurationMinutes} min" : null }.Where(x => !string.IsNullOrWhiteSpace(x)));
            SemanticProperties.SetDescription(detail, $"{place.Title}. {meta.Text}");
            if (plus is null) return;
            var add = string.Format(TextResource("RevNearbyAdd"), place.Title);
            SemanticProperties.SetDescription(plus, add);
            ToolTipProperties.SetText(plus, add);
        };
        return row;
    }

    private static Button Chip(string text, Func<Task> click, bool selected)
    {
        var button = Button(text, click);
        button.TextTransform = TextTransform.None;
        button.FontSize = 14;
        button.CharacterSpacing = 0;
        button.SetDynamicResource(BackgroundColorProperty, selected ? "RevAction" : "RevCard");
        button.SetDynamicResource(Microsoft.Maui.Controls.Button.TextColorProperty, selected ? "RevActionText" : "RevInk");
        if (selected) SemanticProperties.SetHint(button, TextResource("UxCurrentSection"));
        return button;
    }

    private static string ModeTitle(string mode) => TextResource(mode switch
    {
        "DRIVE" => "UXAuditRouteDrive", "TRANSIT" => "UXAuditRouteTransit", _ => "UXAuditRouteWalk"
    });

    private async Task ChooseModeAsync(DayNearbyResult result)
    {
        string[] modes = ["WALK", "TRANSIT", "DRIVE"];
        var choice = await Shell.Current.DisplayActionSheetAsync(TextResource("RevNearbyMode"),
            TextResource("CommonCancel"), null, modes.Select(ModeTitle).ToArray());
        var mode = modes.FirstOrDefault(m => ModeTitle(m) == choice);
        if (mode == null || mode == _map.Mode || !Current(result) || !_map.CanRoute) return;
        _map.SetMode(mode);
        await LoadAsync();
    }
}
