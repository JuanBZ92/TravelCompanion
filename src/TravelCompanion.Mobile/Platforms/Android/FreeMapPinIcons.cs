using Android.Gms.Maps.Model;
using Graphics = Android.Graphics;
using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Platforms.Android;

internal static class FreeMapPinIcons
{
    // One descriptor per image, shared across city changes and native marker rebuilds.
    private static readonly Dictionary<string, BitmapDescriptor> Icons = [];

    public static void Apply(MarkerOptions marker, FreeMapPinStyle style, int count, bool badgeBelowAnchor)
    {
        marker.Anchor(0.5f, badgeBelowAnchor ? 0f : 1f);
        if (count > 1)
        {
            using var badge = CreateBadge(count);
            marker.SetIcon(badge);
            marker.InvokeZIndex(style.Priority);
            return;
        }
        if (!Icons.TryGetValue(style.ImageName, out var icon))
        {
            var resource = style.ImageName switch
            {
                "kyoto_pin" => Resource.Drawable.kyoto_pin,
                "kyoto_pin_selected" => Resource.Drawable.kyoto_pin_selected,
                "pin_free" => Resource.Drawable.pin_free,
                "pin_free_selected" => Resource.Drawable.pin_free_selected,
                "pin_pass_selected" => Resource.Drawable.pin_pass_selected,
                _ => Resource.Drawable.pin_pass
            };
            Icons[style.ImageName] = icon = BitmapDescriptorFactory.FromResource(resource);
        }

        marker.SetIcon(icon);
        marker.InvokeZIndex(style.Priority);
    }

    private static BitmapDescriptor CreateBadge(int count)
    {
        var resources = global::Android.App.Application.Context.Resources!;
        var scale = resources.DisplayMetrics!.Density;
        using var paint = new Graphics.Paint(Graphics.PaintFlags.AntiAlias);
        // The canvas below already converts dp to physical pixels.
        paint.TextSize = 15;
        var text = count.ToString();
        var width = Math.Max(68, 43 + paint.MeasureText(text));
        using var bitmap = Graphics.Bitmap.CreateBitmap((int)(width * scale), (int)(42 * scale),
            Graphics.Bitmap.Config.Argb8888!)!;
        using var canvas = new Graphics.Canvas(bitmap);
        canvas.Scale(scale, scale);
        paint.Color = Graphics.Color.Rgb(184, 164, 139);
        canvas.DrawRoundRect(0, 0, width, 42, 21, 21, paint);
        paint.Color = Graphics.Color.Rgb(255, 250, 242);
        canvas.DrawRoundRect(1, 1, width - 1, 41, 20, 20, paint);
        using var symbol = Graphics.BitmapFactory.DecodeResource(resources, Resource.Drawable.kyoto_locked);
        using var bounds = new Graphics.Rect(9, 9, 27, 33);
        if (symbol is not null) canvas.DrawBitmap(symbol, null, bounds, paint);
        paint.Color = Graphics.Color.Rgb(65, 46, 36);
        paint.TextAlign = Graphics.Paint.Align.Center;
        canvas.DrawText(text, (width + 20) / 2, 26, paint);
        return BitmapDescriptorFactory.FromBitmap(bitmap);
    }
}
