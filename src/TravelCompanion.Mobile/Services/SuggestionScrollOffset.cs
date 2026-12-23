namespace TravelCompanion.Mobile.Services;

internal static class SuggestionScrollOffset
{
    internal static double VisibleHeight(double viewport, double top, double windowHeight, double keyboardInset)
    {
        var available = windowHeight - keyboardInset - top;
        return keyboardInset > 0 && available > 0 ? Math.Min(viewport, available) : viewport;
    }

    public static double Calculate(double current, double viewport, double top, double height)
    {
        // Reserve up to two short suggestion rows, keeping the input visible on small screens.
        var preview = Math.Min(160, Math.Max(0, viewport - height - 24));
        var maximum = Math.Max(0, top - 12);
        var minimum = Math.Clamp(top + height + preview + 12 - viewport, 0, maximum);
        return Math.Clamp(current, minimum, maximum);
    }

    public static double RequiredBottomSpace(double viewport, double target, double contentHeight)
        => Math.Max(0, target + viewport - contentHeight);
}
