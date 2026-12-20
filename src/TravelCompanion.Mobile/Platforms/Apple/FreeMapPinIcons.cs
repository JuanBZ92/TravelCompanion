#if IOS || MACCATALYST
using CoreGraphics;
using Foundation;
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
                result.Image = pin.ClusterCount > 1 ? CreateBadge(pin.ClusterCount)
                    : UIImage.FromBundle(style.ImageName + ".png");
                var halfHeight = (result.Image?.Size.Height ?? 48) / 2;
                result.CenterOffset = new CGPoint(0, pin.BadgeBelowAnchor ? halfHeight : -halfHeight);
                return result;
            };
        };
    }

    private static UIImage CreateBadge(int count)
    {
        using var text = new NSString(count.ToString());
        var attributes = new UIStringAttributes
        {
            Font = UIFont.BoldSystemFontOfSize(15),
            ForegroundColor = UIColor.FromRGB(65, 46, 36)
        };
        var size = text.GetSizeUsingAttributes(attributes);
        var width = Math.Max(68, (double)size.Width + 43);
        using var renderer = new UIGraphicsImageRenderer(new CGSize(width, 42));
        return renderer.CreateImage(_ =>
        {
            using var badge = UIBezierPath.FromRoundedRect(new CGRect(0.5, 0.5, width - 1, 41), 20);
            UIColor.FromRGB(255, 250, 242).SetFill();
            UIColor.FromRGB(184, 164, 139).SetStroke();
            badge.Fill();
            badge.Stroke();
            using var symbol = UIImage.FromBundle("kyoto_locked.png");
            symbol?.Draw(new CGRect(9, 9, 18, 24));
            text.DrawString(new CGPoint((width + 20 - size.Width) / 2, (42 - size.Height) / 2), attributes);
        });
    }
}
#endif
