#if !WINDOWS
using Microsoft.Maui.Controls.Maps;
using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Controls;

internal sealed class NearbyMapPin : Pin
{
    internal DayNearbyPlace Entry { get; }

    internal NearbyMapPin(DayNearbyPlace entry)
    {
        Entry = entry;
        Label = entry.Place.Title;
        Location = new Location((double)entry.Place.Latitude, (double)entry.Place.Longitude);
    }
}

internal sealed class DayMapPin : Pin
{
    public DayMapMarker Marker { get; }
    public string Numbers { get; }
    public bool Active { get; }

    public DayMapPin(DayMapMarker marker, Guid? activeId)
    {
        Marker = marker;
        Numbers = marker.Numbers(activeId);
        Active = marker.Contains(activeId);
        Label = string.Join(" · ", marker.Visits.Select(stop => $"{stop.Number} {stop.Item.Title}"));
        Location = new Location((double)marker.Latitude, (double)marker.Longitude);
    }
}
#endif
