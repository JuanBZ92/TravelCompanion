using TravelCompanion.Mobile.Controls;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
#if !WINDOWS
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Maps;
#endif

namespace TravelCompanion.Mobile.Pages;

public sealed class ExploreMapPanel : ContentView
{
    private readonly AuthSessionService _sessions = MauiProgram.Services.GetRequiredService<AuthSessionService>();
    private readonly Border _error;
    private readonly Label _message = EditorialUi.Text("", 15);
    private readonly Button _retry;
    private ExplorePlace[] _places = [];
    private (string Scope, bool Free)? _scope;
    private string? _city;
    private string? _selection;
    private ExploreCamera? _camera;
    private bool _queued;
    private bool _centerSelection;
    private bool _resultsChanged;
    private double _captionScale;
    private double _headerHeight;
    private bool _initialMove;
    private bool _restore;
    private readonly MarkerZoom _markerZoom = new();
#if !WINDOWS
    private readonly BatchedMap _map = new() { IsShowingUser = false, MapType = MapType.Street };
    private readonly Dictionary<string, ExploreMapPin> _pins = new(StringComparer.Ordinal);
#if ANDROID
    private readonly Platforms.Android.MapZoomControls _zoom;
    private readonly ExploreMapOpening _opening = new();
    private readonly Grid _cover = new();
    private readonly ActivityIndicator _spinner = new()
    {
        HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center
    };
#endif
#endif

    public event Action<ExplorePlace>? Selected;
    internal event Action<ExplorePlace[], int>? OverlapSelected;

    public ExploreMapPanel()
    {
        var root = new Grid { SafeAreaEdges = SafeAreaEdges.None };
        root.SetDynamicResource(BackgroundColorProperty, "RevMapBase");
#if !WINDOWS
        _map.BindNativeTheme();
        _map.Loaded += (_, _) => QueueLayout();
        _map.HandlerChanged += (_, _) => { _restore = true; QueueLayout(); };
        _map.SizeChanged += (_, _) => { _centerSelection = true; QueueLayout(); };
        _map.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(_map.VisibleRegion)) CaptureCamera();
        };
        root.Add(_map);
#if ANDROID
        Platforms.Android.ExploreMapPinIcons.Configure();
        _zoom = new(_map);
        _zoom.CameraReady += (_, _) => QueueLayout();
        root.Add(_zoom);
        _cover.SetDynamicResource(BackgroundColorProperty, "RevMapBase");
        _spinner.SetDynamicResource(ActivityIndicator.ColorProperty, "RevAccent");
        _spinner.SetBinding(SemanticProperties.DescriptionProperty,
            new Binding("[UxMapLoading]", source: LocalizationResourceManager.Instance));
        _cover.Add(_spinner);
        root.Add(_cover);
        ResetOpening();
        _map.HandlerChanging += (_, _) => ResetOpening();
        _map.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(_map.NativeTheme) || _opening.Stage == ExploreMapStage.Ready) return;
            ResetOpening();
            QueueLayout();
        };
#elif IOS || MACCATALYST
        Platforms.Apple.ExploreMapPinIcons.Configure(_map);
#endif
#endif
        _retry = EditorialUi.Button("", () =>
        {
#if ANDROID
            ResetOpening();
#endif
            _restore = true;
            QueueLayout();
            return Task.CompletedTask;
        });
        _error = EditorialUi.Card(new VerticalStackLayout { Children = { _message, _retry } }, 12);
        _error.Margin = new Thickness(12);
        _error.VerticalOptions = LayoutOptions.Center;
        _error.IsVisible = false;
        root.Add(_error);
        Content = root;
        Loaded += (_, _) =>
        {
            _sessions.StateChanged += SessionChanged;
            LocalizationResourceManager.Instance.CultureChanged += CultureChanged;
            if (_scope is not null && !Current) Clear();
            else QueueLayout();
        };
        Unloaded += (_, _) =>
        {
            _sessions.StateChanged -= SessionChanged;
            LocalizationResourceManager.Instance.CultureChanged -= CultureChanged;
            _markerZoom.Reset();
#if ANDROID
            if (_opening.Stage == ExploreMapStage.Loading) ResetOpening();
#endif
        };
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsVisible) && IsVisible) QueueLayout();
        };
    }

    private static string Text(string key) => LocalizationResourceManager.Instance[key];
    private (string, bool) CurrentScope => (_sessions.SyncScope, _sessions.IsFreeMapPreview);
    private bool Current => ExploreMapLayout.CanRead(_sessions) && _scope == CurrentScope;
    private void SessionChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(() => { if (!Current) Clear(); });
    private void CultureChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(QueueLayout);

    internal void SetHeaderHeight(double height)
    {
        if (height <= 0 || _headerHeight == height) return;
        _headerHeight = height;
        _error.Margin = new Thickness(12, height + 12, 12, 12);
#if ANDROID
        _spinner.Margin = new Thickness(0, height, 0, 0);
#endif
        _restore = true;
        QueueLayout();
    }

    public void Render(IReadOnlyList<ExplorePlace> places, string citySlug, string? selectedKey)
    {
        if (!ExploreMapLayout.CanRead(_sessions)) { Clear(); return; }
        var scope = CurrentScope;
        if (_scope != scope || _city != citySlug)
        {
            Clear();
            _scope = scope;
            _city = citySlug;
        }
        var rows = ExploreMapLayout.Locations(places);
        var changed = !_places.SequenceEqual(rows);
        if (changed) _markerZoom.Reset();
        _resultsChanged |= changed;
        _places = rows;
#if ANDROID
        if (rows.Length == 0 && _opening.Stage != ExploreMapStage.Ready) ResetOpening();
#endif
        _centerSelection |= _selection != selectedKey;
        _selection = selectedKey;
        QueueLayout();
    }

    public void Clear()
    {
        _markerZoom.Reset();
        _scope = null;
        _city = _selection = null;
        _camera = null;
        _initialMove = _restore = _centerSelection = _resultsChanged = false;
        _places = [];
        _error.IsVisible = false;
#if ANDROID
        ResetOpening();
#endif
#if !WINDOWS
        using (_map.BeginUpdate())
        {
            foreach (var pin in _pins.Values) pin.MarkerClicked -= MarkerClicked;
            _pins.Clear();
            if (_map.Pins.Count > 0) _map.Pins.Clear();
        }
#endif
    }

    private void QueueLayout() => QueueLayout(0);

    private int _layoutVersion;
    private void QueueLayout(int attempt)
    {
        if (_queued) return;
        _queued = true;
        Dispatcher.Dispatch(() =>
        {
            _queued = false;
            var version = ++_layoutVersion;
            if (!IsLoaded || !IsVisible || _scope is null) return;
            if (!Current) { Clear(); return; }
#if ANDROID
            if (_opening.Stage == ExploreMapStage.Failed) return;
#endif
            _error.IsVisible = false;
#if !WINDOWS
#if ANDROID
            if (_places.Length > 0 && _opening.Stage == ExploreMapStage.Waiting) AwaitFrame(null);
            if (!_zoom.IsCameraReady || _map.NativeTheme == AppTheme.Unspecified) return;
#endif
            if (_map.Handler is null || !_map.IsLoaded || _map.Width < 48 || _map.Height < 48)
            {
                if (attempt >= 4) { ShowError(); return; }
                Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(400 << attempt), () =>
                {
                    if (version == _layoutVersion && IsLoaded && IsVisible) QueueLayout(attempt + 1);
                });
                return;
            }
            try { LayoutMap(); }
            catch (Exception ex)
            {
                ClientDiagnostics.Record("explore_map_failed", exception: ex);
                ShowError();
            }
#else
            ShowError();
#endif
        });
    }

    private void ShowError()
    {
#if ANDROID
        if (_opening.Stage == ExploreMapStage.Loading) ResetOpening();
#endif
        _message.Text = Text("MapLoadError");
        _retry.Text = Text("UxRetry");
        _error.IsVisible = true;
    }

#if ANDROID
    private void ResetOpening()
    {
        _opening.Reset();
        _spinner.IsRunning = false;
        _cover.IsVisible = _map.InputTransparent = _zoom.InputTransparent = true;
    }

    private int AwaitFrame(ExploreCamera? target)
    {
        var version = _opening.Start(target);
        _spinner.IsRunning = true;
        // The SDK may never call OnMapLoaded offline. Still allow cached pins with a verified camera.
        Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(6), () => OnCityFrame(version, deadline: true));
        return version;
    }

    internal void OnCityFrame(int version, bool deadline = false)
    {
        if (!_opening.Pending(version)) return;
        if (!Current) { Clear(); return; }
        if (!IsLoaded || !IsVisible) { ResetOpening(); return; }
        ExploreCamera? actual = null;
        try { actual = Platforms.Android.ExploreMapCamera.Read(_map); }
        catch (Exception ex) { ClientDiagnostics.Record("explore_map_frame_failed", exception: ex); }
        _opening.Complete(version, actual, deadline);
        if (_opening.Stage == ExploreMapStage.Loading) return;
        _spinner.IsRunning = false;
        if (_opening.Stage == ExploreMapStage.Failed) { ShowError(); return; }
        _cover.IsVisible = _map.InputTransparent = _zoom.InputTransparent = false;
    }
#endif

#if !WINDOWS
    private void CaptureCamera()
    {
#if ANDROID
        if (_opening.Stage != ExploreMapStage.Ready) return;
#endif
        if (_camera is null || _restore || !IsLoaded || !IsVisible || _map.Width <= 0
            || _map.VisibleRegion is not { LongitudeDegrees: > 0 } region) return;
        var scale = region.LongitudeDegrees / _map.Width;
        // The native map can report its default world bounds after the first fit.
        // Never feed that transient scale back into the pin layout.
        if (_initialMove)
        {
            _initialMove = false;
            if (scale > _captionScale * 5)
            {
                _restore = true;
                QueueLayout();
                return;
            }
        }
        _camera = new ExploreCamera(region.Center.Latitude, region.Center.Longitude, scale).ShiftForHeader(-_headerHeight);
        // Panning does not touch pins. Reconsider caption spacing only after a zoom.
        if (scale > _captionScale * 1.3 || scale < _captionScale / 1.3) QueueLayout();
    }

    private void LayoutMap()
    {
        if (_places.Length == 0) { UpdatePins([]); return; }
        var width = _map.Width;
        var height = _map.Height;
        var visibleHeight = height - _headerHeight;
        if (visibleHeight < 48) return;
        var camera = _camera ?? ExploreCamera.Fit(_places, width, visibleHeight);
        var selected = _places.FirstOrDefault(place => place.Key == _selection);
        if (_centerSelection && selected is not null) camera = camera.CenterOn(selected);
        else if (_resultsChanged && selected is null && !_places.Any(place => camera.Contains(place, width, visibleHeight)))
            camera = camera.CenterOn(_places[0]);
        var move = _restore || _camera != camera;
        _initialMove |= _camera == null;
        _restore = _centerSelection = _resultsChanged = false;
        _captionScale = camera.Scale;
        _camera = camera;
        UpdatePins(ExploreMapLayout.Markers(_places, _selection, camera, Text("ExplorePassPlace")));
        // Keep the stored camera centered on the usable area. The native map also paints behind the header.
        camera = camera.ShiftForHeader(_headerHeight);
#if ANDROID
        if (_opening.Stage == ExploreMapStage.Loading)
        {
            _initialMove = false;
            if (_opening.Target != camera)
                Platforms.Android.ExploreMapCamera.Fit(_map, camera, this, AwaitFrame(camera));
            return;
        }
#endif
        if (move)
            _map.MoveToRegion(new MapSpan(new Location(camera.Latitude, camera.Longitude),
                Math.Min(179, camera.LatitudeScale * height), Math.Min(359, camera.Scale * width)));
    }

    private void UpdatePins(IReadOnlyList<ExploreMarker> markers)
    {
        using var update = _map.BeginUpdate();
        var current = markers.ToDictionary(marker => marker.Key);
        foreach (var (key, pin) in _pins.ToArray())
        {
            if (current.TryGetValue(key, out var next) && pin.Marker == next) continue;
            pin.MarkerClicked -= MarkerClicked;
            _map.Pins.Remove(pin);
            _pins.Remove(key);
        }
        foreach (var marker in markers)
        {
            if (_pins.ContainsKey(marker.Key)) continue;
            var pin = new ExploreMapPin(marker);
            pin.MarkerClicked += MarkerClicked;
            _map.Pins.Add(pin);
            _pins.Add(marker.Key, pin);
        }
    }

    private void MarkerClicked(object? sender, PinClickedEventArgs args)
    {
        args.HideInfoWindow = true;
        if (sender is not ExploreMapPin pin || _camera is not { } camera
            || !Current || !IsLoaded || !IsVisible || _pins.GetValueOrDefault(pin.Marker.Key) != pin) return;
        var marker = pin.Marker;
        var choices = ExploreMapLayout.Choices(_places, marker, camera);
        var index = Array.FindIndex(choices, place => place.Key == marker.Key);
        if (index < 0) return;
        try
        {
            var separate = choices.Any(place => place.Latitude != marker.Latitude || place.Longitude != marker.Longitude);
            if (_markerZoom.Next(camera, marker.Latitude, marker.Longitude, separate) is { } zoom)
            {
                var target = zoom.ShiftForHeader(_headerHeight);
                _map.MoveToRegion(new MapSpan(new Location(target.Latitude, target.Longitude),
                    target.LatitudeScale * _map.Height, target.Scale * _map.Width));
                return;
            }
            if (choices.Length > 1) OverlapSelected?.Invoke(choices, index);
            else Selected?.Invoke(choices[index]);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ClientDiagnostics.Record("explore_map_select_failed", exception: ex); }
    }
#endif
}
