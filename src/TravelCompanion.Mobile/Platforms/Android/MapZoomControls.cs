using Android.Gms.Maps;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using MauiMap = Microsoft.Maui.Controls.Maps.Map;

namespace TravelCompanion.Mobile.Platforms.Android;

// The SDK zoom buttons are smaller than 48 dp. Keep camera gestures and pins native.
internal sealed class MapZoomControls : VerticalStackLayout
{
    private readonly MauiMap _map;
    private GoogleMap? _camera;
    private int _bottomInset;
    private MapView? _waitingForLayout;
    public bool IsCameraReady { get; private set; }
    public event EventHandler? CameraReady;

    public MapZoomControls(MauiMap map)
    {
        _map = map;
        HorizontalOptions = LayoutOptions.End;
        VerticalOptions = LayoutOptions.End;
        Margin = new Thickness(8);
        Spacing = 4;
        IsVisible = false;
        Children.Add(CreateButton("+", "MapZoomIn", true));
        Children.Add(CreateButton("−", "MapZoomOut", false));
        map.HandlerChanged += (_, _) => Connect();
        map.HandlerChanging += (_, _) =>
        {
            StopWaitingForLayout();
            IsCameraReady = false;
            _camera = null;
            IsVisible = false;
        };
        map.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(map.IsVisible)) IsVisible = _camera is not null && map.IsVisible;
        };
        Connect();
    }

    private void Connect()
    {
        if (_map.Handler?.PlatformView is MapView view)
            view.GetMapAsync(new Ready(this, view));
    }

    public void SetBottomInset(int inset)
    {
        if (inset == _bottomInset) return;
        _bottomInset = inset;
        Margin = new Thickness(8, 8, 8, 8 + inset);
        if (_map.Handler?.PlatformView is MapView view) UpdatePadding(view);
    }

    private void UpdatePadding(MapView view)
    {
        var density = view.Resources?.DisplayMetrics?.Density ?? 1;
        _camera?.SetPadding(0, 0, 0, (int)Math.Round(_bottomInset * density));
    }

    // OnMapReady can run while the native view is still hidden or has no bounds.
    private void CheckCameraBounds(MapView view)
    {
        if (view.Width <= 0 || view.Height <= 0)
        {
            if (CameraReady is not null && _waitingForLayout is null)
            {
                _waitingForLayout = view;
                view.LayoutChange += OnMapLayout;
            }
            return;
        }

        StopWaitingForLayout();
        IsCameraReady = true;
        CameraReady?.Invoke(this, EventArgs.Empty);
    }

    private void OnMapLayout(object? sender, global::Android.Views.View.LayoutChangeEventArgs e)
    {
        if (_waitingForLayout is { } view && ReferenceEquals(sender, view)
            && ReferenceEquals(_map.Handler?.PlatformView, view))
            CheckCameraBounds(view);
    }

    private void StopWaitingForLayout()
    {
        if (_waitingForLayout is not { } view) return;
        view.LayoutChange -= OnMapLayout;
        _waitingForLayout = null;
    }

    private Button CreateButton(string label, string description, bool zoomIn)
    {
        var button = EditorialUi.Button(label, () =>
        {
            if (_camera is { } camera && _map.IsVisible && _map.IsZoomEnabled)
            {
                using var change = zoomIn ? CameraUpdateFactory.ZoomIn() : CameraUpdateFactory.ZoomOut();
                camera.AnimateCamera(change);
            }
            return Task.CompletedTask;
        });
        button.WidthRequest = button.HeightRequest = 48;
        button.Padding = 0;
        button.FontSize = 24;
        button.FontAutoScalingEnabled = false;
        button.BackgroundColor = EditorialUi.Paper;
        button.BorderColor = EditorialUi.Line;
        button.BorderWidth = 1;
        button.SetBinding(SemanticProperties.DescriptionProperty,
            new Binding($"[{description}]", source: LocalizationResourceManager.Instance));
        return button;
    }

    private sealed class Ready(MapZoomControls owner, MapView view) : Java.Lang.Object, IOnMapReadyCallback
    {
        private readonly WeakReference<MapZoomControls> _owner = new(owner);
        private readonly WeakReference<MapView> _view = new(view);

        public void OnMapReady(GoogleMap googleMap)
        {
            if (!_owner.TryGetTarget(out var controls) || !_view.TryGetTarget(out var current)
                || !ReferenceEquals(controls._map.Handler?.PlatformView, current)) return;
            googleMap.UiSettings.ZoomControlsEnabled = false;
            // Each page already offers its own access-aware Maps action. The SDK toolbar overlaps zoom.
            googleMap.UiSettings.MapToolbarEnabled = false;
            controls._camera = googleMap;
            controls.UpdatePadding(current);
            controls.IsVisible = controls._map.IsVisible;
            controls.CheckCameraBounds(current);
        }
    }
}
