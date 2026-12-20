namespace TravelCompanion.Mobile.Pages;

public partial class FreeMapPage
{
    // Android scales larger fonts non-linearly. The title can stay the same height
    // even when a 16 sp caption is already enlarged. Use the activity's actual scale.
    private bool HasLargeText() =>
        PassFilter.Handler?.MauiContext?.Context?.Resources?.Configuration?.FontScale >= 1.3f;
}
