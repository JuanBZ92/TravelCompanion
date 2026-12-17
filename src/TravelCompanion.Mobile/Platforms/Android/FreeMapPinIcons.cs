using Android.Gms.Maps.Model;
using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Platforms.Android;

internal static class FreeMapPinIcons
{
    // One descriptor per image, shared across city changes and native marker rebuilds.
    private static readonly Dictionary<string, BitmapDescriptor> Icons = [];

    public static void Apply(MarkerOptions marker, FreeMapPinStyle style)
    {
        if (!Icons.TryGetValue(style.ImageName, out var icon))
        {
            var resource = style.ImageName switch
            {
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
}
