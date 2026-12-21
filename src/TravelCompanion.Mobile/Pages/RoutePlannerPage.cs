using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Pages;

public sealed class RoutePlannerPage : TripScopedPage
{
    private readonly AuthSessionService sessions;
    private readonly Func<bool> current;
    private readonly RoutePlannerViewModel model;
    private bool visible;

    public RoutePlannerPage(ScheduleItemDto destination, TodayHotelBaseDto? hotel, IReadOnlyList<ScheduleItemDto> items,
        string zoneId, AuthSessionService sessions, TravelCompanionApiClient api, ILocationService location,
        Func<bool> parentCurrent, string initialMode = "WALK", bool fromCurrent = false)
    {
        this.sessions = sessions;
        var user = sessions.CurrentUserId; var trip = sessions.CurrentTripId; var version = sessions.ContextVersion;
        current = () => visible && parentCurrent() && sessions.HasSession && sessions.CurrentUserId == user
            && sessions.CurrentTripId == trip && sessions.ContextVersion == version;
        model = new(destination, hotel, items, zoneId, current,
            () => sessions.CanCalculateRoutes && sessions.HasKnownValidAccess,
            location.GetCurrentLocationAsync, async (request, ct) => {
                var token = await sessions.GetTokenAsync();
                if (!current() || !sessions.CanCalculateRoutes || !sessions.HasKnownValidAccess || string.IsNullOrWhiteSpace(token)) return null;
                return await api.GetItineraryRouteAsync(token, destination.Id, request, ct);
            }, initialMode, fromCurrent);
        BindingContext = model;
        BackgroundColor = EditorialUi.Paper; SafeAreaEdges = SafeAreaEdges.All;
        var header = new Grid { ColumnDefinitions = [new(new GridLength(48)), new(GridLength.Star), new(new GridLength(48))], Padding = new Thickness(11, 0) };
        var back = EditorialUi.Icon("kyoto_back.png", EditorialUi.TextResource("UxClose"), () => Navigation.PopModalAsync());
        back.Padding = new Thickness(20, 18);
        back.VerticalOptions = LayoutOptions.Center;
        header.Add(back);
        var title = EditorialUi.Text(Text("Title"), 14);
        title.FontFamily = "OpenSansSemibold";
        title.TextColor = EditorialUi.Ink;
        title.HorizontalTextAlignment = TextAlignment.Center;
        title.VerticalOptions = LayoutOptions.Center;
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level1);
        header.Add(title, 1);

        var body = new VerticalStackLayout { Padding = new Thickness(26, 11, 26, 24), Spacing = 16 };
        var result = new VerticalStackLayout { Spacing = 6 };
        result.SetBinding(IsVisibleProperty, nameof(model.HasResult));
        var caption = EditorialUi.Text("", 14);
        caption.FontFamily = "OpenSansSemibold";
        caption.SetBinding(Label.TextProperty, nameof(model.DepartureCaption));
        result.Add(caption);
        var departure = EditorialUi.Heading("", 66, SemanticHeadingLevel.Level2);
        departure.CharacterSpacing = -2.2;
        departure.LineHeight = 1.05;
        departure.SetBinding(Label.TextProperty, nameof(model.DepartureTime));
        result.Add(departure);
        var duration = EditorialUi.Text("");
        duration.SetBinding(Label.TextProperty, nameof(model.Duration));
        result.Add(duration);
        var marginSummary = EditorialUi.Text("");
        marginSummary.SetBinding(Label.TextProperty, nameof(model.MarginSummary));
        result.Add(marginSummary);
        body.Add(result);

        var progress = new ActivityIndicator { Color = EditorialUi.Accent };
        progress.SetBinding(ActivityIndicator.IsRunningProperty, nameof(model.Busy));
        progress.SetBinding(IsVisibleProperty, nameof(model.Busy));
        body.Add(progress);
        var status = EditorialUi.Text("", 14);
        status.SetBinding(Label.TextProperty, nameof(model.Status));
        body.Add(status);

        static BoxView Divider() => new() { HeightRequest = 1, Color = EditorialUi.Line };
        body.Add(Divider());
        var places = new Grid
        {
            ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)],
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)],
            ColumnSpacing = 12, RowSpacing = 4
        };
        var from = EditorialUi.Text(Text("Origin"), 14);
        from.FontFamily = "OpenSansSemibold";
        from.VerticalOptions = LayoutOptions.Center;
        places.Add(from);
        var origin = new Picker { ItemsSource = model.Origins.ToList(), MinimumHeightRequest = 48, TextColor = EditorialUi.Ink, Title = Text("Origin") };
        origin.FontFamily = "OpenSansSemibold";
        origin.FontSize = 17;
        origin.SetBinding(Picker.SelectedItemProperty, nameof(model.SelectedOrigin));
        SemanticProperties.SetDescription(origin, Text("Origin"));
        places.Add(origin, 1);
        var to = EditorialUi.Text(Text("Destination"), 14);
        to.FontFamily = "OpenSansSemibold";
        to.VerticalOptions = LayoutOptions.Center;
        places.Add(to, 0, 1);
        var reservation = EditorialUi.Button(destination.Title, async () => {
            if (!current()) return;
            var detail = MauiProgram.Services.GetRequiredService<ScheduleItemDetailViewModel>();
            detail.ApplyQueryAttributes(new Dictionary<string, object> { ["ScheduleItem"] = destination });
            await Navigation.PushModalAsync(new ScheduleItemDetailPage(detail));
        });
        reservation.HorizontalOptions = LayoutOptions.Start;
        reservation.FontFamily = "OpenSansSemibold";
        reservation.FontSize = 17;
        SemanticProperties.SetHint(reservation, Text("Reservation"));
        places.Add(reservation, 1, 1);
        places.Add(EditorialUi.Text(model.Timing, 14), 1, 2);
        body.Add(places);
        if (!string.IsNullOrWhiteSpace(destination.LocationName) && !string.Equals(destination.LocationName, destination.Title, StringComparison.OrdinalIgnoreCase))
            body.Add(EditorialUi.Text(destination.LocationName, 14));
        body.Add(Divider());
        var mode = EditorialUi.Text(Text("Mode"), 14);
        mode.FontFamily = "OpenSansSemibold";
        body.Add(mode);
        var modes = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 9 };
        var column = 0;
        foreach (var (value, key, icon) in new[] { ("WALK", "UXAuditRouteWalk", "kyoto_walk.png"), ("TRANSIT", "UXAuditRouteTransit", "kyoto_bus.png"), ("DRIVE", "UXAuditRouteDrive", "kyoto_car.png") })
        {
            var button = EditorialUi.Button(EditorialUi.TextResource(key), () => { model.Mode = value; return Task.CompletedTask; });
            button.Padding = new Thickness(4, 8);
            button.MinimumHeightRequest = 80;
            button.FontSize = 14;
            button.CornerRadius = 12;
            button.ImageSource = icon;
            button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Top, 6);
            button.BorderWidth = 1;
            void SetSelected()
            {
                var selected = model.Mode == value;
                button.BackgroundColor = selected ? EditorialUi.Selection : Colors.Transparent;
                button.BorderColor = selected ? EditorialUi.Accent : EditorialUi.Line;
                button.FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None;
                SemanticProperties.SetHint(button, selected ? EditorialUi.TextResource("UxCurrentSection") : null);
            }
            SetSelected();
            model.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(model.Mode)) SetSelected(); };
            modes.Add(button, column++);
        }
        body.Add(modes);
        var buffer = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 12 };
        var bufferLabel = EditorialUi.Text(Text("Margin"), 14);
        bufferLabel.FontFamily = "OpenSansSemibold";
        bufferLabel.VerticalOptions = LayoutOptions.Center;
        buffer.Add(bufferLabel);
        var margin = new Picker { ItemsSource = model.Margins.Select(value => $"{value} min").ToList(), SelectedIndex = model.Margins.ToList().IndexOf(model.Margin), MinimumHeightRequest = 48, TextColor = EditorialUi.Ink, Title = Text("Margin") };
        SemanticProperties.SetDescription(margin, Text("Margin"));
        margin.SelectedIndexChanged += (_, _) => { if (margin.SelectedIndex >= 0) model.Margin = model.Margins[margin.SelectedIndex]; };
        buffer.Add(margin, 1);
        body.Add(buffer);
        body.Add(Divider());
        body.Add(EditorialUi.Text(Text("Disclaimer"), 14));
        var actions = new VerticalStackLayout { Padding = new Thickness(26, 12, 26, 16), Spacing = 8, BackgroundColor = EditorialUi.Paper };
        var calculate = EditorialUi.Button(Text("Calculate"), model.EstimateAsync, primary: true);
        calculate.SetBinding(IsEnabledProperty, nameof(model.CanEstimate)); actions.Add(calculate);
        var maps = EditorialUi.Button(Text("Maps"), async () => {
            if (!current()) return;
            if (!await Launcher.Default.TryOpenAsync(model.MapsUri) && current())
                await DisplayAlertAsync("YUKU", Text("MapsFailed"), EditorialUi.TextResource("UxOk"));
        });
        actions.Add(maps);
        void UpdateActions()
        {
            calculate.IsVisible = !model.HasResult && (model.CanEstimate || model.Busy);
            maps.Style = (Style)Application.Current!.Resources[model.HasResult || !calculate.IsVisible ? "KyotoPrimary" : "KyotoTextAction"];
        }
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(model.HasResult) or nameof(model.CanEstimate)) UpdateActions();
        };
        UpdateActions();
        var root = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
        root.Add(new KyotoMasthead { HorizontalOptions = LayoutOptions.Start, Margin = new Thickness(26, 14, 0, 6) });
        root.Add(header, 0, 1); root.Add(new ScrollView { Content = body }, 0, 2); root.Add(actions, 0, 3); Content = root;
    }

    protected override void OnAppearing() { visible = true; base.OnAppearing(); sessions.StateChanged += SessionChanged; model.RefreshAccess(); }
    protected override void OnDisappearing() { visible = false; sessions.StateChanged -= SessionChanged; model.Cancel(); base.OnDisappearing(); }
    private void SessionChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(model.RefreshAccess);
    private static string Text(string suffix) => EditorialUi.TextResource("RoutePlanner" + suffix);
}
