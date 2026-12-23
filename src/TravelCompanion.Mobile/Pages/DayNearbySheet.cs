using Microsoft.Maui.Controls.Shapes;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using static TravelCompanion.Mobile.Pages.EditorialUi;

namespace TravelCompanion.Mobile.Pages;

internal sealed class DayNearbySheet : Grid
{
    private readonly DayMapPanel _map;
    private readonly ScheduleViewModel _model;
    private readonly AuthSessionService _session = MauiProgram.Services.GetRequiredService<AuthSessionService>();
    private readonly DayGap? _gap;
    private readonly VerticalStackLayout _body = new() { Padding = new Thickness(22, 8, 22, 16), Spacing = 3 };
    private readonly HorizontalStackLayout _filters = new() { Spacing = 6, Padding = new Thickness(12, 0) };
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Func<DayNearbyResult, DayNearbyPlace, Task> _add;
    private readonly Action _close;
    private DayNearbyResult? _result;
    private ExploreFilter _filter;
    private bool _loading;

    internal DayNearbySheet(DayMapPanel map, ScheduleViewModel model, DayGap? gap, Action close,
        Func<DayNearbyResult, DayNearbyPlace, Task> add)
    {
        _map = map;
        _model = model;
        _gap = gap;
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
            Content = new ScrollView { Content = _body }
        };
        panel.SetDynamicResource(BackgroundColorProperty, "RevBase");
        this.Add(panel, 0, 1);
        _map.NearbyInvalidated += OnInvalidated;
    }

    private void OnInvalidated(object? sender, EventArgs e)
    {
        _close();
    }

    internal void Stop()
    {
        _map.NearbyInvalidated -= OnInvalidated;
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
            var result = await _map.LoadNearbyAsync(_gap, _lifetime.Token, retry);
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
        _body.Clear();
        _filters.Clear();
        var result = _result;
        var title = TextResource(result?.AlongRoute == true ? "DayMapNearby" : "DayMapNearbyStop");
        var heading = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center };

        heading.Add(Heading(_gap?.Label ?? title, 23, SemanticHeadingLevel.Level2));
        var exit = Icon("rev_close.png", TextResource("AssistantClose"), () => { _close(); return Task.CompletedTask; });
        exit.SetAppTheme<ImageSource>(ImageButton.SourceProperty, "rev_close.png", "rev_close_night.png");
        var header = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) } };
        header.Add(heading);
        if (result != null && _gap != null)
            header.Add(new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { Text(_gap.Range, 14) } }, 1);
        else header.Add(exit, 1);
        _body.Add(header);
        if (_loading)
        {
            _map.UpdateSuggestions([]);
            var spinner = new ActivityIndicator { IsRunning = true, HeightRequest = 32, WidthRequest = 32 };
            spinner.SetDynamicResource(ActivityIndicator.ColorProperty, "RevAccent");
            _body.Add(spinner);
            return;
        }
        if (result is null)
        {
            _body.Add(Text(TextResource("UxActionFailed"), 15));
            _body.Add(Button(TextResource("UxRetry"), () => LoadAsync(true)));
            return;
        }
        var scope = Chip(title + "  ×", () => { _close(); return Task.CompletedTask; }, true);
        scope.SetAppTheme<ImageSource>(Microsoft.Maui.Controls.Button.ImageSourceProperty, "rev_map_pin_night.png", "rev_map_pin.png");
        SemanticProperties.SetDescription(scope, $"{TextResource("AssistantClose")} · {title}");
        _filters.Add(scope);
        foreach (var filter in new[] { ExploreFilter.Food, ExploreFilter.Tea, ExploreFilter.Walk })
            _filters.Add(Chip(TextResource("Explore" + filter), () =>
            {
                if (Current(result)) { _filter = _filter == filter ? ExploreFilter.All : filter; Render(); }
                return Task.CompletedTask;
            }, _filter == filter));

        if (_map.CanRoute)
            _filters.Add(Chip(ModeTitle(_map.Mode) + "  ⌄", () => ChooseModeAsync(result), false));

        if (result.Offline) _body.Add(Text(TextResource("RevNearbyOffline"), 13));
        var places = result.Places.Where(p => _filter == ExploreFilter.All || ExploreCatalog.Category(p.Place) == _filter)
            .Take(3).ToArray();
        _map.UpdateSuggestions(places);
        if (places.Length == 0)
        {
            var reason = result.Origin?.HasCoordinates != true ? "RevNearbyNoPoint"
                : result.Places.Count == 0 ? "RevNearbyNoData" : "RevNearbyNoHits";
            _body.Add(Text(TextResource(reason), 15));
        }
        foreach (var place in places)
        {
            if (place != places[0])
            {
                var divider = new BoxView { HeightRequest = 1 };
                divider.SetDynamicResource(BoxView.ColorProperty, "RevLine");
                _body.Add(divider);
            }
            _body.Add(PlaceRow(result, place));
        }
        if (result.Places.Count == 0 || result.Offline)
            _body.Add(Button(TextResource("UxRetry"), () => LoadAsync(true)));
        if (_session.CanUseAssistant)
        {
            var ask = Button(TextResource("RevNearbyAsk"), () => Current(result)
                ? _model.OpenNearbyAssistantAsync(_gap) : Task.CompletedTask);
            ask.SetDynamicResource(BackgroundColorProperty, "RevCard");
            ask.SetAppTheme<ImageSource>(Microsoft.Maui.Controls.Button.ImageSourceProperty, "rev_arrow.png", "rev_arrow_night.png");
            ask.ContentLayout = new Microsoft.Maui.Controls.Button.ButtonContentLayout(
                Microsoft.Maui.Controls.Button.ButtonContentLayout.ImagePosition.Right, 12);
            ask.TextTransform = TextTransform.None;
            ask.FontFamily = "Newsreader";
            ask.FontSize = 17;
            ask.CharacterSpacing = 0;
            _body.Add(ask);
        }
    }

    private Grid PlaceRow(DayNearbyResult result, DayNearbyPlace entry)
    {
        var place = entry.Place;
        var distance = string.Format(LocalizationResourceManager.Instance.CurrentCulture,
            TextResource(result.AlongRoute ? "RevNearbyDistance" : "RevStopDistance"), entry.DistanceMeters);
        var meta = string.Join("  ·  ", new[] { place.Category, distance,
            place.SuggestedDurationMinutes > 0 ? $"{place.SuggestedDurationMinutes} min" : null }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var row = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            Padding = new Thickness(0, 1), ColumnSpacing = 6
        };
        var detail = Button("", () => Current(result)
            ? Shell.Current.GoToAsync(nameof(RecommendationDetailPage), new ShellNavigationQueryParameters
                { ["Recommendation"] = place, ["IsUnlocked"] = true }) : Task.CompletedTask);
        SemanticProperties.SetDescription(detail, $"{place.Title}. {meta}");
        row.Add(detail);
        var info = new VerticalStackLayout { InputTransparent = true, VerticalOptions = LayoutOptions.Center };
        info.Add(Heading(place.Title, 19, SemanticHeadingLevel.Level3));
        info.Add(Text(meta, 13));
        row.Add(info);
        if (_model.CanEditSelectedDay)
        {
            var plus = Icon("rev_plus.png", string.Format(TextResource("RevNearbyAdd"), place.Title),
                () => Current(result) && _model.CanEditSelectedDay ? _add(result, entry) : Task.CompletedTask);
            plus.SetAppTheme<ImageSource>(ImageButton.SourceProperty, "rev_plus.png", "rev_plus_night.png");
            plus.SetDynamicResource(BackgroundColorProperty, "RevSoft");
            plus.CornerRadius = 24;
            row.Add(plus, 1);
        }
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
