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
        map.HandlerChanging += (_, _) => { _camera = null; IsVisible = false; };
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
            controls.IsVisible = controls._map.IsVisible;
        }
    }
}
