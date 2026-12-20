namespace TravelCompanion.Mobile.Platforms.Android;

internal static class FreeMapViewport
{
    public static bool CanRender(bool cameraReady, double width, double height, double headerHeight, bool hasSelection)
        => cameraReady && width > 0 && height > 0 && (hasSelection || headerHeight > 0);

    public static double FitHeader(double radiusKm, double northKm, double width, double height, double headerBottom)
    {
        // Android fits the requested region to the shorter map edge. The 48 dp
        // marker is anchored at its bottom, above the geographic coordinate.
        const double pinHeight = 48, gap = 8;
        var space = height / 2 - headerBottom - pinHeight - gap;
        if (space < pinHeight || northKm <= 0) return radiusKm;

        var halfSpan = Math.Min(width, height) / 2;
        return Math.Max(radiusKm, northKm * halfSpan / space);
    }
}
