#if !WINDOWS
using Microsoft.Maui.Maps;
using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Controls;

public sealed class BatchedMap : Microsoft.Maui.Controls.Maps.Map
{
    private readonly MapUpdateBatch updates;
    public BatchedMap() => updates = new(property => Handler?.UpdateValue(property));
    public BatchedMap(MapSpan region) : base(region) => updates = new(property => Handler?.UpdateValue(property));
    public IDisposable BeginUpdate() => updates.Begin();
    internal bool DeferUpdate(string property) => updates.Defer(property);

#if ANDROID
    internal Platforms.Android.MapZoomControls ZoomControls { get; private set; } = null!;
#endif

    internal void AttachTo(Grid container, View sheet, View? mapHost = null)
    {
        container.Children.Insert(0, this);
#if ANDROID
        ZoomControls = new Platforms.Android.MapZoomControls(this);
        container.Children.Add(ZoomControls);
#endif
        // Continue the map behind the two 30 dp corners, keeping its controls
        // and attribution above the sheet, including after a handler change.
        void UpdateInset()
        {
            var inset = sheet.IsVisible ? 30 : 0;
            (mapHost ?? container).Margin = new Thickness(0, 0, 0, -inset);
#if ANDROID
            ZoomControls.SetBottomInset(inset);
#elif IOS || MACCATALYST
            if (Handler?.PlatformView is MapKit.MKMapView view)
            {
                var margins = view.LayoutMargins;
                margins.Bottom = inset;
                view.LayoutMargins = margins;
            }
#endif
        }

        sheet.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsVisible)) UpdateInset();
        };
        HandlerChanged += (_, _) => UpdateInset();
        UpdateInset();
    }
}
#endif
