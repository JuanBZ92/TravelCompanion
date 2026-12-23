using Android.Gms.Maps;
using Android.Gms.Maps.Model;
using Microsoft.Maui.Maps.Handlers;
using TravelCompanion.Mobile.Controls;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Platforms.Android;

// MAUI animates MoveToRegion, which can show a journey from the SDK's default location.
// Only the first fit is instant. Leave MAUI's camera movement listener in place.
internal sealed class ExploreMapCamera(ExploreMapPanel panel, int version)
    : Java.Lang.Object, GoogleMap.IOnMapLoadedCallback
{
    private readonly WeakReference<ExploreMapPanel> _panel = new(panel);

    internal static void Fit(BatchedMap map, ExploreCamera target, ExploreMapPanel panel, int version)
    {
        if (map.Handler is not IMapHandler { Map: { } native }) return;
        var latitude = Math.Min(179, target.LatitudeScale * map.Height) / 2;
        var longitude = Math.Min(359, target.Scale * map.Width) / 2;
        using var southWest = new LatLng(target.Latitude - latitude, target.Longitude - longitude);
        using var northEast = new LatLng(target.Latitude + latitude, target.Longitude + longitude);
        using var bounds = new LatLngBounds(southWest, northEast);
        using var change = CameraUpdateFactory.NewLatLngBounds(bounds, 0);
        native.MoveCamera(change);
        native.SetOnMapLoadedCallback(new ExploreMapCamera(panel, version));
    }

    public void OnMapLoaded()
    {
        if (_panel.TryGetTarget(out var panel)) panel.OnCityFrame(version);
    }

    internal static ExploreCamera? Read(BatchedMap map)
    {
        if (map.Width <= 0 || map.Handler is not IMapHandler { Map: { } native }) return null;
        var bounds = native.Projection?.VisibleRegion?.LatLngBounds;
        if (bounds?.Northeast is not { } ne || bounds.Southwest is not { } sw
            || native.CameraPosition?.Target is not { } center) return null;
        return new(center.Latitude, center.Longitude, (ne.Longitude - sw.Longitude) / map.Width);
    }
}
