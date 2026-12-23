#if !WINDOWS
using Microsoft.Maui.Controls.Maps;
using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Controls;

internal sealed class ExploreMapPin : Pin
{
    public ExploreMarker Marker { get; }
    public ExploreMapPin(ExploreMarker marker)
    {
        Marker = marker;
        Label = marker.Label;
        Type = marker.Locked ? PinType.Generic : PinType.Place;
        Location = new Location((double)marker.Latitude, (double)marker.Longitude);
    }
}
#endif
