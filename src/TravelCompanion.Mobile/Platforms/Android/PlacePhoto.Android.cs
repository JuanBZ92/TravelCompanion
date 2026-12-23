namespace TravelCompanion.Mobile.Services;

internal static partial class PlacePhoto
{
    private static bool CanDecode(byte[] bytes)
    {
        using var sample = new Android.Graphics.BitmapFactory.Options { InSampleSize = 4 };
        using var image = Android.Graphics.BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, sample);
        return image is not null;
    }
}
