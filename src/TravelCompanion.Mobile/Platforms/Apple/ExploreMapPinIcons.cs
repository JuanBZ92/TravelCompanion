#if IOS || MACCATALYST
using CoreGraphics;
using MapKit;
using Microsoft.Maui.Maps.Handlers;
using TravelCompanion.Mobile.Controls;
using TravelCompanion.Mobile.ViewModels;
using UIKit;
using IMap = Microsoft.Maui.Maps.IMap;

namespace TravelCompanion.Mobile.Platforms.Apple;

internal static class ExploreMapPinIcons
{
    private static bool _configured;

    public static void Configure(BatchedMap map)
    {
        if (!_configured)
        {
            _configured = true;
            MapHandler.Mapper.ModifyMapping(nameof(IMap.Pins), (handler, surface, original) =>
            {
                if (surface is BatchedMap batched && batched.DeferUpdate(nameof(IMap.Pins))) return;
                original?.Invoke(handler, surface);
            });
        }
        map.HandlerChanged += (_, _) =>
        {
            if (map.Handler?.PlatformView is not MKMapView nativeMap) return;
            nativeMap.GetViewForAnnotation = (view, annotation) =>
            {
                if (annotation is MKUserLocation) return null;
                var pin = map.Pins.OfType<ExploreMapPin>()
                    .FirstOrDefault(candidate => ReferenceEquals(candidate.MarkerId, annotation));
                if (pin is null) return null;
                var visual = view.DequeueReusableAnnotation(nameof(ExploreMapPin)) as PlaceAnnotation
                    ?? new PlaceAnnotation(annotation);
                visual.Annotation = annotation;
                visual.Render(pin.Marker);
                return visual;
            };
        };
    }

    private sealed class PlaceAnnotation : MKAnnotationView
    {
        private readonly UILabel _symbol = MakeLabel();
        private readonly UILabel _shackle = MakeLabel();
        private readonly UILabel _lock = MakeLabel();
        private readonly UILabel _caption = MakeLabel();
        private readonly UILabel _badge = MakeLabel();
        private static readonly UIColor Ink = UIColor.FromRGB(21, 19, 15);
        private static readonly UIColor Cream = UIColor.FromRGB(245, 238, 228);
        private static readonly UIColor Gold = UIColor.FromRGB(207, 176, 119);

        private static UILabel MakeLabel() => new()
        {
            UserInteractionEnabled = false, TextAlignment = UITextAlignment.Center, ClipsToBounds = true,
            AdjustsFontSizeToFitWidth = true, MinimumScaleFactor = .8f, IsAccessibilityElement = false
        };

        internal PlaceAnnotation(IMKAnnotation annotation) : base(annotation, nameof(ExploreMapPin))
        {
            CanShowCallout = false;
            DisplayPriority = MKFeatureDisplayPriority.Required;
            IsAccessibilityElement = true;
            _caption.Font = UIFont.SystemFontOfSize(11) ?? _caption.Font;
            _caption.BackgroundColor = Cream;
            _caption.TextColor = Ink;
            _caption.Layer.CornerRadius = 8;
            _badge.BackgroundColor = Gold;
            _badge.TextColor = Ink;
            _badge.Font = UIFont.BoldSystemFontOfSize(12) ?? _badge.Font;
            _symbol.Font = UIFont.BoldSystemFontOfSize(17) ?? _symbol.Font;
            _symbol.TextColor = Cream;
            _shackle.Layer.BorderColor = Ink.CGColor;
            _shackle.Layer.BorderWidth = 2;
            _shackle.Layer.CornerRadius = 5;
            _lock.Layer.CornerRadius = 2;
            _lock.BackgroundColor = Ink;
            AddSubviews(_symbol, _shackle, _lock, _caption, _badge);
        }

        internal void Render(ExploreMarker marker)
        {
            var width = marker.ShowCaption ? 112 : 48;
            Bounds = new CGRect(0, 0, width, marker.ShowCaption ? 64 : 48);
            CenterOffset = new CGPoint(0, marker.ShowCaption ? 8 : 0);
            ZPriority = SelectedZPriority = marker.Active ? 110 : marker.Locked ? 99 : 100;
            AccessibilityLabel = marker.Label;
            var size = marker.Active ? 40 : 32;
            _symbol.Frame = new CGRect((width - size) / 2, (48 - size) / 2, size, size);
            _symbol.Text = marker.Locked ? "" : "✦";
            _symbol.BackgroundColor = marker.Locked ? UIColor.FromRGB(217, 208, 195) : Ink;
            _symbol.Layer.BorderColor = (marker.Active ? Gold : marker.Locked ? Ink : Cream).CGColor;
            _symbol.Layer.BorderWidth = marker.Active ? 3 : 2;
            _symbol.Layer.CornerRadius = size / 2;
            _shackle.Hidden = _lock.Hidden = !marker.Locked;
            _shackle.Frame = new CGRect(width / 2 - 5, 16, 10, 10);
            _lock.Frame = new CGRect(width / 2 - 7, 23, 14, 9);
            _caption.Frame = new CGRect(0, 44, width, 20);
            _caption.Hidden = !marker.ShowCaption;
            _caption.Text = marker.ShowCaption ? marker.Caption : "";
            var badge = marker.Count > 1 ? 14 : 8;
            _badge.Frame = new CGRect(width / 2 + 13 - badge / 2, 11 - badge / 2, badge, badge);
            _badge.Layer.CornerRadius = badge / 2;
            _badge.Text = marker.Count > 1 ? "+" : "";
            _badge.Hidden = marker.Count < 2 && !marker.Saved;
        }
    }
}
#endif
