#if IOS || MACCATALYST
using Foundation;
using UIKit;

namespace TravelCompanion.Mobile.Services;

internal static partial class PlacePhoto
{
    private static bool CanDecode(byte[] bytes)
    {
        using var data = NSData.FromArray(bytes);
        using var image = UIImage.LoadFromData(data);
        return image is not null;
    }
}
#endif
