#if IOS || MACCATALYST
using CoreGraphics;
using MapKit;
using TravelCompanion.Mobile.Controls;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;
using UIKit;

namespace TravelCompanion.Mobile.Platforms.Apple;

internal static class FreeMapPinIcons
{
    public static void Configure(BatchedMap map)
    {
        map.HandlerChanged += (_, _) =>
        {
            if (map.Handler?.PlatformView is not MKMapView nativeMap) return;
            nativeMap.GetViewForAnnotation = (view, annotation) =>
            {
                if (annotation is MKUserLocation) return null;
                var pin = map.Pins.OfType<RecommendationMapPin>()
                    .FirstOrDefault(candidate => ReferenceEquals(candidate.MarkerId, annotation));
                if (pin?.BindingContext is not FreeMapMarkerDto marker) return null;

                var style = FreeMapPinStyle.For(marker.Access, pin.IsSelected);
                var result = view.DequeueReusableAnnotation(style.ImageName)
                    ?? new MKAnnotationView(annotation, style.ImageName);
                result.Annotation = annotation;
                result.CanShowCallout = false;
                result.DisplayPriority = MKFeatureDisplayPriority.Required;
                result.ZPriority = result.SelectedZPriority = 100 + style.Priority;
                result.Image = UIImage.FromBundle(style.ImageName + ".png");
                result.CenterOffset = new CGPoint(0, -24);
                return result;
            };
        };
    }
}
#endif
