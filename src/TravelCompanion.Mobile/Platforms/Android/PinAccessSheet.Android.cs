namespace TravelCompanion.Mobile.Pages;

public partial class PinAccessSheet
{
    partial void PrepareNativeAccessibility(VisualElement backdrop)
    {
        if (backdrop.Handler?.PlatformView is not global::Android.Views.ViewGroup view) return;
        var previous = view.ImportantForAccessibility;
        var focus = view.DescendantFocusability;
        _nativeAccessibility = hidden =>
        {
            if (!ReferenceEquals(backdrop.Handler?.PlatformView, view)) return;
            view.ImportantForAccessibility = hidden
                ? global::Android.Views.ImportantForAccessibility.NoHideDescendants
                : previous;
            view.DescendantFocusability = hidden
                ? global::Android.Views.DescendantFocusability.BlockDescendants
                : focus;
        };
    }
}
