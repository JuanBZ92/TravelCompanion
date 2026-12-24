#if IOS || MACCATALYST
using MapKit;
using TravelCompanion.Mobile.Controls;
using UIKit;

namespace TravelCompanion.Mobile.Platforms.Apple;

internal static class DayMapPinIcons
{
    public static void SetInsets(BatchedMap map, Thickness inset)
    {
        if (map.Handler?.PlatformView is MKMapView nativeMap)
            nativeMap.LayoutMargins = new UIEdgeInsets((nfloat)inset.Top, 0, (nfloat)inset.Bottom, (nfloat)inset.Right);
    }

    public static void Configure(BatchedMap map)
    {
        map.HandlerChanged += (_, _) =>
        {
            if (map.Handler?.PlatformView is not MKMapView nativeMap) return;
            nativeMap.GetViewForAnnotation = (view, annotation) =>
            {
                if (annotation is MKUserLocation) return null;
                if (map.Pins.OfType<NearbyMapPin>().FirstOrDefault(candidate =>
                    ReferenceEquals(candidate.MarkerId, annotation)) is { } nearby)
                {
                    var idea = view.DequeueReusableAnnotation(nameof(NearbyMapPin)) as MKMarkerAnnotationView
                        ?? new MKMarkerAnnotationView(annotation, nameof(NearbyMapPin));
                    idea.Annotation = annotation;
                    idea.CanShowCallout = false;
                    idea.DisplayPriority = MKFeatureDisplayPriority.Required;
                    idea.ZPriority = idea.SelectedZPriority = 111;
                    idea.MarkerTintColor = UIColor.FromRGB(138, 101, 50);
                    idea.GlyphTintColor = UIColor.FromRGB(245, 238, 228);
                    idea.GlyphText = "+";
                    idea.AccessibilityLabel = nearby.Label;
                    return idea;
                }
                var pin = map.Pins.OfType<DayMapPin>()
                    .FirstOrDefault(candidate => ReferenceEquals(candidate.MarkerId, annotation));
                if (pin is null) return null;
                const string key = nameof(DayMapPin);
                var result = view.DequeueReusableAnnotation(key) as MKMarkerAnnotationView
                    ?? new MKMarkerAnnotationView(annotation, key);
                result.Annotation = annotation;
                result.CanShowCallout = false;
                result.DisplayPriority = MKFeatureDisplayPriority.Required;
                result.ZPriority = result.SelectedZPriority = pin.Active ? 110 : 100;
                result.MarkerTintColor = UIColor.FromRGB(21, 19, 15);
                result.GlyphTintColor = pin.Active ? UIColor.FromRGB(207, 176, 119) : UIColor.FromRGB(245, 238, 228);
                result.GlyphText = pin.Numbers;
                result.AccessibilityLabel = pin.Label;
                return result;
            };
        };
    }
}
#endif
