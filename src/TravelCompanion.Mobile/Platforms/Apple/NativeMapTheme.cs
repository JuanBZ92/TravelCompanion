#if IOS || MACCATALYST
using MapKit;
using TravelCompanion.Mobile.Controls;
using UIKit;

namespace TravelCompanion.Mobile.Platforms.Apple;

internal static class NativeMapTheme
{
    public static void Configure(BatchedMap map)
    {
        map.HandlerChanged += (_, _) => Apply();
        map.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(BatchedMap.NativeTheme)) Apply();
        };
        Apply();

        void Apply()
        {
            if (map.Handler?.PlatformView is MKMapView native)
                native.OverrideUserInterfaceStyle = map.NativeTheme == AppTheme.Dark
                    ? UIUserInterfaceStyle.Dark : UIUserInterfaceStyle.Light;
        }
    }
}
#endif
