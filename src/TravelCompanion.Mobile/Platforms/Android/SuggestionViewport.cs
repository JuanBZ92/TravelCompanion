using AndroidX.Core.View;
using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Platforms.Android;

// Edge-to-edge windows can keep the full ScrollView height while the keyboard
// covers its lower part. Don't subtract the keyboard twice on resized windows.
internal static class SuggestionViewport
{
    internal static double VisibleHeight(ScrollView scroll)
    {
        if (scroll.Handler?.PlatformView is not global::Android.Views.View native || native.RootView is not { } root)
            return scroll.Height;
        var ime = ViewCompat.GetRootWindowInsets(native)?.GetInsets(WindowInsetsCompat.Type.Ime())?.Bottom ?? 0;
        var density = native.Resources?.DisplayMetrics?.Density ?? 1f;
        var position = new int[2];
        native.GetLocationInWindow(position);
        return SuggestionScrollOffset.VisibleHeight(scroll.Height, position[1] / density, root.Height / density, ime / density);
    }
}
