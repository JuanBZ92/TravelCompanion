#if ANDROID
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

                // The paid map only receives places that passed catalog authorization.
                var style = recommendationPin.BindingContext is FreeMapMarkerDto marker
                    ? FreeMapPinStyle.For(marker.Access, recommendationPin.IsSelected)
                    : FreeMapPinStyle.ForCatalog(recommendationPin.IsSelected);
                FreeMapPinIcons.Apply(handler.PlatformView, style,
                    recommendationPin.ClusterCount, recommendationPin.BadgeBelowAnchor);
            });
#endif
    }
}
