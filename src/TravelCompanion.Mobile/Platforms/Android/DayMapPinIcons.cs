using Android.Gms.Maps.Model;
using Microsoft.Maui.Maps.Handlers;
using TravelCompanion.Mobile.Controls;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using Graphics = Android.Graphics;

namespace TravelCompanion.Mobile.Platforms.Android;

internal static class DayMapPinIcons
{
    private static bool configured;

    // FitDay runs after CameraReady. Apply padding before MoveToRegion, never in a
    // later callback that could restore padding from another day or an open sheet.
    public static void SetInsets(BatchedMap map, Thickness inset)
    {
        if (map.Handler is not IMapHandler { Map: { } googleMap }) return;
        var scale = DeviceDisplay.Current.MainDisplayInfo.Density;
        googleMap.SetPadding(0, (int)Math.Ceiling(inset.Top * scale),
            (int)Math.Ceiling(inset.Right * scale), (int)Math.Ceiling(inset.Bottom * scale));
    }

    public static void PlaceNearby(BatchedMap map, Grid surface, Button button, IReadOnlyList<DayMapMarker> markers)
    {
        if (surface.Width <= 0 || surface.Height <= 0 || button.Width <= 0 || button.Height <= 0 ||
            map.Handler is not IMapHandler { Map: { } googleMap }) return;
        try
        {
            using var projection = googleMap.Projection;
            if (projection is null) return;
            var density = DeviceDisplay.Current.MainDisplayInfo.Density;
            var pins = new List<(double X, double Y)>(markers.Count);
            foreach (var marker in markers)
            {
                using var location = new LatLng((double)marker.Latitude, (double)marker.Longitude);
                using var point = projection.ToScreenLocation(location);
                if (point is not null) pins.Add((point.X / density, point.Y / density));
            }
            (button.TranslationX, button.TranslationY) = DayMapFrame.NearbyOffset(pins,
                surface.Width, surface.Height, button.Width, button.Height, button.Margin.Top);
        }
        catch (Java.Lang.RuntimeException ex)
        {
            ClientDiagnostics.Record("day_map_projection_failed", exception: ex);
        }
    }

    public static void Configure()
    {
        if (configured) return;
        configured = true;
        MapPinHandler.Mapper.AppendToMapping(nameof(DayMapPin), (handler, pin) =>
        {
            if (pin is DayMapPin stop) Apply(handler.PlatformView, stop.Label, stop.Numbers, stop.Active);
            else if (pin is NearbyMapPin place) Apply(handler.PlatformView, place.Label, "+", false, true);
        });
    }

    private static void Apply(MarkerOptions marker, string label, string glyph, bool active, bool suggestion = false)
    {
        static Graphics.Color Ink(string key) =>
            Graphics.Color.ParseColor(RevampPalette.Get(key, AppTheme.Light).ToHex());
        var scale = (float)DeviceDisplay.Current.MainDisplayInfo.Density;
        using var paint = new Graphics.Paint(Graphics.PaintFlags.AntiAlias)
        {
            TextSize = (suggestion ? 20 : 15) * scale,
            TextAlign = Graphics.Paint.Align.Center
        };
        paint.SetTypeface(Graphics.Typeface.DefaultBold);
        var width = (int)Math.Ceiling(Math.Max(48 * scale, paint.MeasureText(glyph) + 26 * scale));
        var height = (int)Math.Ceiling(48 * scale);
        using var bitmap = Graphics.Bitmap.CreateBitmap(width, height, Graphics.Bitmap.Config.Argb8888!);
        using var canvas = new Graphics.Canvas(bitmap);
        var inset = (active ? 3 : 7) * scale;
        paint.Color = Ink(active ? "RevGold" : "RevCream");
        canvas.DrawRoundRect(inset, inset, width - inset, height - inset, height / 2f, height / 2f, paint);
        inset += (active ? 3 : 2) * scale;
        paint.Color = Ink(suggestion ? "RevAccent" : "RevBlack");
        canvas.DrawRoundRect(inset, inset, width - inset, height - inset, height / 2f, height / 2f, paint);
        paint.Color = Ink("RevCream");
        canvas.DrawText(glyph, width / 2f, (height - paint.Ascent() - paint.Descent()) / 2f, paint);
        marker.SetIcon(BitmapDescriptorFactory.FromBitmap(bitmap));
        marker.Anchor(.5f, .5f);
        marker.ContentDescription(label);
        marker.InvokeZIndex(suggestion ? 11 : active ? 10 : 1);
    }
}
