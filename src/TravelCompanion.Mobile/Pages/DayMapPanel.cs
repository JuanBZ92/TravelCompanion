using System.ComponentModel;
using TravelCompanion.Mobile.Controls;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
#if !WINDOWS
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Maps;
#endif

namespace TravelCompanion.Mobile.Pages;

public sealed partial class DayMapPanel : ContentView
{
    private readonly AuthSessionService _sessions = MauiProgram.Services.GetRequiredService<AuthSessionService>();
    private readonly CarouselView _cards = new()
    {
        Loop = false, IsScrollAnimated = false, PeekAreaInsets = new Thickness(22, 0),
        VerticalOptions = LayoutOptions.End, BackgroundColor = Colors.Transparent
    };
    private readonly Button _nearby;
    private readonly Label _message = EditorialUi.Text("", 15);
    private readonly Button _retry;
    private readonly Border _notice;
    private readonly Grid _surface = new() { InputTransparent = true, CascadeInputTransparent = false };
    private ScheduleViewModel? _model;
    private IReadOnlyList<DayStop> _stops = [];
    private IReadOnlyList<DayMapMarker> _markers = [];
    private bool _syncing;
    private bool _alignCard;
    private bool _frameQueued;
    private bool _choosing;
    private bool _failed;
    private string? _scope;
    private Guid? _selected;
    private Guid? _focus;
#if !WINDOWS
    private readonly BatchedMap _map = new() { IsShowingUser = false, MapType = MapType.Street };
#if ANDROID
    private readonly Platforms.Android.MapZoomControls _zoom;
    private bool _placementQueued;
#endif
#endif
    public event EventHandler? NearbyRequested;

    public DayMapPanel()
    {
        var root = new Grid();
        root.SetDynamicResource(BackgroundColorProperty, "RevMapBase");
#if !WINDOWS
        _map.BindNativeTheme();
#if ANDROID
        Platforms.Android.DayMapPinIcons.Configure();
        _zoom = new(_map);
        _zoom.CameraReady += (_, _) => LayoutCards();
#elif IOS || MACCATALYST
        Platforms.Apple.DayMapPinIcons.Configure(_map);
#endif
        _map.SizeChanged += (_, _) => LayoutCards();
        root.Add(_map);
#if ANDROID
        _surface.Add(_zoom);
#endif
#endif
        root.Add(_surface);
        _nearby = EditorialUi.Button("", () =>
        {
            if (IsCurrent) NearbyRequested?.Invoke(this, EventArgs.Empty);
            return Task.CompletedTask;
        });
        _nearby.SetDynamicResource(BackgroundColorProperty, "RevCard");
        _nearby.SetAppTheme<ImageSource>(Button.ImageSourceProperty, "rev_search.png", "rev_search_night.png");
        _nearby.Padding = new Thickness(16, 8);
        _nearby.Margin = new Thickness(12);
        _nearby.HorizontalOptions = LayoutOptions.Start;
        _nearby.VerticalOptions = LayoutOptions.Start;
        _nearby.SizeChanged += (_, _) => QueueFrame();
#if ANDROID
        _map.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(_map.VisibleRegion)) QueueNearbyPlacement();
        };
#endif
        _surface.Add(_nearby);
        _retry = EditorialUi.Button("", () => { Refresh(); return Task.CompletedTask; });
        _notice = EditorialUi.Card(new VerticalStackLayout { Children = { _message, _retry } }, 10);
        _notice.HorizontalOptions = LayoutOptions.Center;
        _notice.Margin = new Thickness(12, 4);
        _surface.Add(_notice);
        _cards.ItemTemplate = new DataTemplate(CreateCard);
        _cards.HandlerChanged += (_, _) => { if (_alignCard) QueueFrame(); };
        _cards.SizeChanged += (_, _) => { if (_alignCard) QueueFrame(); };
        _cards.CurrentItemChanged += (_, args) =>
        {
            // Replacing a source can report its former index before the native carousel
            // has scrolled to the new position. Only user selection should update the VM.
            if (!_syncing && !_alignCard && IsVisible && args.CurrentItem is DayStop stop
                && ReferenceEquals(stop, _cards.CurrentItem) && IsCurrentStop(stop)) Select(stop);
        };
        root.Add(_cards);
        Content = root;
        Loaded += (_, _) =>
        {
            LocalizationResourceManager.Instance.CultureChanged += OnCultureChanged;
            Connectivity.Current.ConnectivityChanged += OnConnectionChanged;
            _sessions.StateChanged += OnSessionChanged;
            Connect();
            _ready.TrySetResult(true);
        };
        Unloaded += (_, _) =>
        {
            LocalizationResourceManager.Instance.CultureChanged -= OnCultureChanged;
            Connectivity.Current.ConnectivityChanged -= OnConnectionChanged;
            _sessions.StateChanged -= OnSessionChanged;
            Deactivate();
            _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Disconnect();
        };
        SizeChanged += (_, _) => LayoutCards();
    }

    private bool IsCurrent => IsLoaded && _model is not null && DayMapMarker.CanRead(_sessions)
        && _scope == _sessions.SyncScope;
    private bool IsCurrentStop(DayStop stop) => IsCurrent && ReferenceEquals(_stops, _model!.DayStops)
        && _stops.Any(row => ReferenceEquals(row, stop)) && _model.IsVisibleStop(stop.Item);
    private static string Text(string key) => LocalizationResourceManager.Instance[key];

    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        if (IsLoaded) Connect();
    }

    private void Disconnect()
    {
        if (_model is not null) _model.PropertyChanged -= OnScheduleChanged;
        _model = null;
        _alignCard = false;
    }

    private void Connect()
    {
        Disconnect();
        _model = BindingContext as ScheduleViewModel;
        if (_model is not null) _model.PropertyChanged += OnScheduleChanged;
        Refresh();
    }

    private void OnCultureChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(Refresh);
    private void OnConnectionChanged(object? sender, ConnectivityChangedEventArgs e) => Dispatcher.Dispatch(() =>
    {
        SyncRoute();
        UpdateNotice();
    });
    private void OnSessionChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(() =>
    {
        if (!IsCurrent || _stops.Count == 0) Refresh();
        else CheckRoute();
    });

    private void OnScheduleChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(ScheduleViewModel.DayStops) or nameof(ScheduleViewModel.ActiveStopId))) return;
        void Update()
        {
            if (_model is null || sender != _model || _syncing) return;
            if (e.PropertyName == nameof(ScheduleViewModel.DayStops) || !IsCurrent) Refresh();
            else if (ReferenceEquals(_stops, _model.DayStops)
                && DayMapMarker.Selected(_stops, _model.ActiveStopId) is { } stop) Select(stop);
        }
        if (Dispatcher.IsDispatchRequired) Dispatcher.Dispatch(Update); else Update();
    }

    private void Refresh()
    {
        if (!IsLoaded) return;
        _scope = _sessions.SyncScope;
        _stops = IsCurrent && _model!.DayStops.FirstOrDefault() is { } first && _model.IsVisibleStop(first.Item)
            ? _model.DayStops : [];
        _markers = DayMapMarker.For(_stops);
        var current = ActiveGapOrigin() ?? DayMapMarker.Selected(_stops, _model?.ActiveStopId);
        _selected = current?.Item.Id;
        _focus = null;
        _alignCard = current is not null;
        _syncing = true;
        try
        {
            // Replace the source so recycled cards also receive a changed language.
            _cards.ItemsSource = _stops.ToArray();
            _cards.IsVisible = current is not null && !_sheetOpen;
            if (_gap is not null && current is not null) _model!.ActiveStopId = current.Item.Id;
            if (current is not null) _cards.CurrentItem = current;
        }
        finally { _syncing = false; }
        _retry.Text = Text("UxRetry");
        _failed = false;
        RenderMap(rebuild: true);
        SyncRoute();
        LayoutCards();
        UpdateNotice();
    }

    private void Select(DayStop stop, bool fromGap = false)
    {
        if (stop.Item.Id == _selected || !IsCurrentStop(stop)) return;
        if (!fromGap) _gap = null;
        _syncing = true;
        try
        {
            _selected = stop.Item.Id;
            _focus = stop.HasCoordinates ? _selected : null;
            _model!.ActiveStopId = stop.Item.Id;
            _cards.CurrentItem = stop;
        }
        finally { _syncing = false; }
        RenderMap(rebuild: false);
        SyncRoute(notify: !fromGap);
        QueueFrame();
    }

    // Called when returning from the agenda, even if the native surface never resized.
    public void Reframe(DayGap? gap = null)
    {
        _gap = gap;
        if (ActiveGapOrigin() is { } stop) Select(stop, fromGap: true);
        ActivateRoutes();
        _alignCard = _selected.HasValue;
        LayoutCards();
        UpdateNotice();
    }

    private void LayoutCards()
    {
        if (!IsLoaded || Width <= 0 || Height <= 0) return;
        var side = Width >= 540 && Height < 320;
        var width = side ? Math.Min(340, Width * .48) : 0;
        var height = side ? 0 : Math.Min(188, Height * .48);
        _cards.HorizontalOptions = side ? LayoutOptions.End : LayoutOptions.Fill;
        _cards.WidthRequest = side ? width : -1;
        _cards.HeightRequest = side ? Height : height;
        // The filters occupy the top of the exposed map while suggestions are open.
        _surface.Margin = _sheetOpen ? new Thickness(0, Math.Min(64, Height * .14), 0, Height * .58)
            : _stops.Count > 0 ? new Thickness(0, 0, width, height) : 0;
        QueueFrame();
    }

    private void QueueFrame()
    {
        if (_frameQueued) return;
        _frameQueued = true;
        Dispatcher.Dispatch(() =>
        {
            _frameQueued = false;
            if (!IsVisible || !IsCurrent) return;
            if (!_sheetOpen && _alignCard && _cards.Handler is not null && _cards.Width > 0 && _cards.Height > 0)
            {
                var index = DayMapMarker.Position(_stops, _selected);
                try
                {
                    if (index >= 0 && IsCurrentStop(_stops[index]))
                    {
                        _cards.CurrentItem = _stops[index];
                        _cards.ScrollTo(index, position: ScrollToPosition.Center, animate: false);
                    }
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
                {
                    // A recreated native carousel may still be laying out the source.
                    // The view model owns the selection while the handler reconnects.
                    ClientDiagnostics.Record("day_map_align_failed", exception: ex);
                }
                finally { _alignCard = false; }
            }
            FitDay();
        });
    }

    private void UpdateNotice()
    {
        if (!IsLoaded) return;
        _nearby.Text = Text(_markers.Count == 0 ? "DayMapExploreCity"
            : _routeBounds is null ? "DayMapNearbyStop" : "DayMapNearby");
        var showNearby = !_sheetOpen && !_failed && IsCurrent && _model?.NearbySchedule is not null
            && _model.SelectedDayFilter is { IsLocked: false } && NearbyRequested is not null;
        if (_nearby.IsVisible != showNearby)
        {
            _nearby.IsVisible = showNearby;
            QueueFrame();
        }
        _retry.IsVisible = _failed;
        var key = !IsCurrent ? "DayMapAccessUnavailable" : _failed ? "MapLoadError"
            : _markers.Count == 0 && _stops.Count > 0 ? "DayMapNoPins"
            : Connectivity.Current.NetworkAccess != NetworkAccess.Internet ? "DayMapOffline" : null;
        _notice.IsVisible = key is not null && !_sheetOpen;
        _notice.VerticalOptions = _failed || _markers.Count == 0 ? LayoutOptions.Center : LayoutOptions.End;
        _message.Text = key is null ? "" : Text(key);
    }

#if !WINDOWS
    private void UpdateMapVisibility() =>
        _map.IsVisible = !_failed && (_markers.Count != 0 || _sheetOpen && _suggestionBounds is { Count: > 0 });
#endif

    private void RenderMap(bool rebuild)
    {
#if !WINDOWS
        try
        {
            UpdateMapVisibility();
            using (_map.BeginUpdate())
            {
                var retained = new HashSet<DayMapMarker>();
                foreach (var old in _map.Pins.OfType<DayMapPin>().ToArray())
                {
                    if (!rebuild && old.Active == old.Marker.Contains(_selected) && old.Numbers == old.Marker.Numbers(_selected))
                    {
                        retained.Add(old.Marker);
                        continue;
                    }
                    old.MarkerClicked -= OnMarkerClicked;
                    _map.Pins.Remove(old);
                }
                foreach (var marker in _markers)
                {
                    if (retained.Contains(marker)) continue;
                    var pin = new DayMapPin(marker, _selected);
                    pin.MarkerClicked += OnMarkerClicked;
                    _map.Pins.Add(pin);
                }
            }
        }
        catch (Exception ex) { MapFailed(ex); }
#else
        _failed = _markers.Count != 0;
#endif
    }

#if ANDROID
    private void QueueNearbyPlacement()
    {
        if (_placementQueued) return;
        _placementQueued = true;
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), () =>
        {
            _placementQueued = false;
            if (IsLoaded && IsVisible && IsCurrent && _nearby.IsVisible && !_sheetOpen && _zoom.IsCameraReady)
                Platforms.Android.DayMapPinIcons.PlaceNearby(_map, _surface, _nearby, _markers);
        });
    }
#endif

    private void FitDay()
    {
#if !WINDOWS
        if (_failed || !IsCurrent || _map.Handler is null) return;
#if ANDROID
        if (!_zoom.IsCameraReady) return;
#endif
        // Reserve space on the camera only. Moving the surface would also move the button.
        var margin = _surface.Margin;
        var nearbyBottom = !_sheetOpen && _nearby.IsVisible
            ? _nearby.Margin.Top + Math.Max(48, _nearby.Height) : 0;
        if (DayMapFrame.For(_suggestionBounds ?? _routeBounds ?? _markers, _map.Width - margin.Right,
            _map.Height - margin.VerticalThickness, _routeBounds is null && !_sheetOpen ? _focus : null,
            nearbyBottom) is not { } frame) return;
        try
        {
            var insets = new Thickness(0, margin.Top + frame.NearbyInset, margin.Right, margin.Bottom);
#if ANDROID
            Platforms.Android.DayMapPinIcons.SetInsets(_map, insets);
#elif IOS || MACCATALYST
            Platforms.Apple.DayMapPinIcons.SetInsets(_map, insets);
#endif
            _map.MoveToRegion(new MapSpan(new(frame.Latitude, frame.Longitude), frame.LatitudeSpan, frame.LongitudeSpan));
#if ANDROID
            QueueNearbyPlacement();
#endif
        }
        catch (Exception ex) { MapFailed(ex); }
#endif
    }

#if !WINDOWS
    private void MapFailed(Exception ex)
    {
        ClientDiagnostics.Record("day_map_failed", exception: ex);
        _failed = true;
        _map.IsVisible = false;
        UpdateNotice();
    }

    private async void OnMarkerClicked(object? sender, PinClickedEventArgs args)
    {
        args.HideInfoWindow = true;
        if (_choosing || sender is not DayMapPin pin || !IsVisible || !IsCurrent || !_map.Pins.Contains(pin)) return;
        var visits = pin.Marker.Visits;
        var stop = visits[0];
        if (visits.Count > 1)
        {
            var choices = visits.Select(visit => $"{visit.Number} · {Time(visit)} · {visit.Item.Title}").ToArray();
            string? choice;
            _choosing = true;
            try
            {
                choice = await Shell.Current.DisplayActionSheetAsync(Text("DayMapChooseVisit"), Text("CommonCancel"), null, choices);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { ClientDiagnostics.Record("day_map_picker_failed", exception: ex); return; }
            finally { _choosing = false; }
            var index = Array.IndexOf(choices, choice);
            if (index < 0 || !IsVisible || !_map.Pins.Contains(pin)) return;
            stop = visits[index];
        }
        if (!IsCurrentStop(stop)) return;
        Select(stop);
        if (stop.IsReservation) Open(stop);
    }
#endif

    private void Open(DayStop stop, bool directions = false)
    {
        if (!IsCurrentStop(stop)) return;
        Select(stop);
        if (directions)
        {
            if (stop.HasDestination && _model!.DirectionsCommand.CanExecute(stop.Item))
                _model.DirectionsCommand.Execute(stop.Item);
        }
        else if (_model!.OpenScheduleItemCommand.CanExecute(stop.Item))
            _model.OpenScheduleItemCommand.Execute(stop.Item);
    }

    private string Time(DayStop stop) =>
        TripDayOverview.PlanTimeLabel(stop.Item, _model?.SelectedDayFilter?.Date ?? stop.Item.Date);

    private Border CreateCard()
    {
        var caption = EditorialUi.Text("", 13);
        caption.SetDynamicResource(StyleProperty, "RevLabel");
        caption.HorizontalTextAlignment = TextAlignment.Center;
        var title = new Button
        {
            FontFamily = "Newsreader", FontSize = 22, MinimumHeightRequest = 48, Padding = 0,
            BackgroundColor = Colors.Transparent, LineBreakMode = LineBreakMode.WordWrap, TextTransform = TextTransform.None
        };
        title.SetDynamicResource(Button.TextColorProperty, "RevInk");
        var unavailable = EditorialUi.Text("", 13);
        unavailable.HorizontalTextAlignment = TextAlignment.Center;
        var directions = new Button { HorizontalOptions = LayoutOptions.Fill, MinimumHeightRequest = 48 };
        directions.SetDynamicResource(StyleProperty, "RevPrimary");
        directions.SetAppTheme<ImageSource>(Button.ImageSourceProperty, "rev_navigation_night.png", "rev_navigation.png");
        var content = new VerticalStackLayout { Spacing = 2, Children = { caption, title, unavailable, directions } };
        var card = EditorialUi.Card(new ScrollView { Content = content }, 12);
        card.Margin = new Thickness(5, 6, 5, 10);
        title.Clicked += (_, _) => { if (card.BindingContext is DayStop stop) Open(stop); };
        directions.Clicked += (_, _) => { if (card.BindingContext is DayStop stop) Open(stop, directions: true); };
        card.BindingContextChanged += (_, _) =>
        {
            if (card.BindingContext is not DayStop stop) return;
            var kind = TripDayOverview.TypeLabel(stop.Item);
            caption.Text = $"{stop.Number:00}  ·  {Time(stop)}  ·  {kind}"
                + (stop.IsNext ? $"  ·  {Text("DayMapNextStop")}" : "");
            caption.SetDynamicResource(Label.TextColorProperty, stop.IsNext ? "RevAccent" : "RevMuted");
            title.Text = string.IsNullOrWhiteSpace(stop.Item.Title) ? kind : stop.Item.Title;
            unavailable.IsVisible = !stop.HasCoordinates;
            unavailable.Text = Text("DayMapNoCoordinates");
            directions.Text = Text("RevAgendaDirections");
            directions.IsVisible = stop.HasDestination;
            SemanticProperties.SetDescription(directions, string.Format(Text("DayMapDirectionsTo"), title.Text));
        };
        return card;
    }
}
