using Android.Gms.Maps.Model;
using Microsoft.Maui.Maps.Handlers;
using TravelCompanion.Mobile.Controls;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using Graphics = Android.Graphics;

namespace TravelCompanion.Mobile.Platforms.Android;

internal static class ExploreMapPinIcons
{
    private static bool _configured;

    public static void Configure()
    {
        if (_configured) return;
        _configured = true;
        MapPinHandler.Mapper.AppendToMapping(nameof(ExploreMapPin), (handler, pin) =>
        {
            if (pin is ExploreMapPin point) Draw(handler.PlatformView, point.Marker);
        });
    }

    private static void Draw(MarkerOptions marker, ExploreMarker point)
    {
        static Graphics.Color Ink(string key) =>
            Graphics.Color.ParseColor(RevampPalette.Get(key, AppTheme.Light).ToHex());
        var density = (float)DeviceDisplay.Current.MainDisplayInfo.Density;
        var height = point.ShowCaption ? 64 : 48;
        using var paint = new Graphics.Paint(Graphics.PaintFlags.AntiAlias)
        {
            TextSize = 11 * density,
            TextAlign = Graphics.Paint.Align.Center
        };
        var caption = point.ShowCaption ? point.Caption : "";
        var width = point.ShowCaption ? Math.Clamp(paint.MeasureText(caption) / density + 14, 48, 112) : 48;
        using var bitmap = Graphics.Bitmap.CreateBitmap((int)Math.Ceiling(width * density),
            (int)Math.Ceiling(height * density), Graphics.Bitmap.Config.Argb8888!);
        using var canvas = new Graphics.Canvas(bitmap);
        var x = bitmap.Width / 2f;
        var y = 24 * density;
        var radius = (point.Active ? 20 : 16) * density;
        var ink = Ink("RevBlack");
        var cream = Ink("RevCream");
        if (point.ShowCaption)
        {
            paint.Color = cream;
            canvas.DrawRoundRect(0, 44 * density, bitmap.Width, bitmap.Height, 8 * density, 8 * density, paint);
            paint.Color = ink;
            var measured = paint.MeasureText(caption);
            if (measured > 100 * density) paint.TextSize *= 100 * density / measured;
            canvas.DrawText(caption, x, 54 * density - (paint.Ascent() + paint.Descent()) / 2f, paint);
        }
        paint.Color = point.Active ? Ink("RevGold") : cream;
        canvas.DrawCircle(x, y, radius, paint);
        radius -= (point.Active ? 3 : 2) * density;
        paint.Color = ink;
        canvas.DrawCircle(x, y, radius, paint);
        if (point.Locked)
        {
            paint.Color = Ink("RevCreamSoft");
            canvas.DrawCircle(x, y, radius - 1.5f * density, paint);
        }
        paint.SetTypeface(Graphics.Typeface.DefaultBold);
        paint.TextSize = 17 * density;
        if (point.Locked)
        {
            paint.Color = ink;
            canvas.DrawCircle(x, y - 3 * density, 5 * density, paint);
            paint.Color = Ink("RevCreamSoft");
            canvas.DrawCircle(x, y - 3 * density, 3 * density, paint);
            paint.Color = ink;
            canvas.DrawRoundRect(x - 7 * density, y - density, x + 7 * density, y + 8 * density,
                2 * density, 2 * density, paint);
        }
        else
        {
            paint.Color = cream;
            canvas.DrawText("✦", x, y - (paint.Ascent() + paint.Descent()) / 2f, paint);
        }
        if (point.Saved || point.Count > 1)
        {
            var badgeX = x + 13 * density;
            var badgeY = 11 * density;
            paint.Color = Ink("RevGold");
            canvas.DrawCircle(badgeX, badgeY, (point.Count > 1 ? 7 : 4) * density, paint);
            if (point.Count > 1)
            {
                paint.Color = ink;
                paint.TextSize = 12 * density;
                canvas.DrawText("+", badgeX, badgeY - (paint.Ascent() + paint.Descent()) / 2f, paint);
            }
        }
        marker.SetIcon(BitmapDescriptorFactory.FromBitmap(bitmap));
        marker.Anchor(.5f, 24f / height);
        marker.ContentDescription(point.Label);
        marker.InvokeZIndex(point.Active ? 10 : point.Locked ? 1 : 2);
    }
}
