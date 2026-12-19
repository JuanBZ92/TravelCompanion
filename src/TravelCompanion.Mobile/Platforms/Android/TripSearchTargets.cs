namespace TravelCompanion.Mobile.Platforms.Android;

internal static class TripSearchTargets
{
    public static void Configure(SearchBar search)
    {
        search.MinimumHeightRequest = 48;
        search.HandlerChanged += static (sender, _) =>
        {
            if (sender is not SearchBar bar || bar.Handler?.PlatformView is not global::Android.Views.View view
                || view.Resources?.DisplayMetrics is not { } metrics) return;

            var minimum = (int)Math.Ceiling(48 * metrics.Density);
            view.FindViewById(Resource.Id.search_close_btn)?.SetMinimumWidth(minimum);
            // AppCompat reserves a bottom inset inside the 48 dp row for the underline.
            if (view.FindViewById(Resource.Id.search_plate) is { } plate)
                plate.SetPadding(plate.PaddingLeft, 0, plate.PaddingRight, 0);
        };
    }
}
