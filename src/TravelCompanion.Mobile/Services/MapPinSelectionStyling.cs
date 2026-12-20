#if ANDROID
using Android.Gms.Maps.Model;
using Microsoft.Maui.Maps.Handlers;
using TravelCompanion.Mobile.Controls;
using TravelCompanion.Mobile.Platforms.Android;
using TravelCompanion.Shared.Dtos;
#endif

namespace TravelCompanion.Mobile.Services;

public static class MapPinSelectionStyling
{
    private static bool _isConfigured;

    public static void Configure()
    {
        if (_isConfigured)
        {
            return;
        }

        _isConfigured = true;

#if ANDROID
        MapPinHandler.Mapper.AppendToMapping(
            nameof(RecommendationMapPin.IsSelected),
            (handler, pin) =>
            {
                if (pin is not RecommendationMapPin recommendationPin)
                {
                    return;
                }

                if (recommendationPin.BindingContext is FreeMapMarkerDto marker)
                {
                    FreeMapPinIcons.Apply(handler.PlatformView, FreeMapPinStyle.For(marker.Access, recommendationPin.IsSelected),
                        recommendationPin.ClusterCount, recommendationPin.BadgeBelowAnchor);
                    return;
                }

                const float selectedPinGoldHue = 43f;
                var hue = recommendationPin.IsSelected
                    ? selectedPinGoldHue
                    : BitmapDescriptorFactory.HueRed;
                handler.PlatformView.SetIcon(BitmapDescriptorFactory.DefaultMarker(hue));
            });
#endif
    }
}
