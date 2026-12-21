using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

internal readonly record struct FreeMapPinStyle(string ImageName, int Priority)
{
    public static FreeMapPinStyle ForCatalog(bool selected) =>
        selected ? new("kyoto_pin_selected", 2) : new("kyoto_pin", 1);

    public static FreeMapPinStyle For(FreeMapMarkerAccess access, bool selected) => (access, selected) switch
    {
        (FreeMapMarkerAccess.Unlocked, true) => new("pin_free_selected", 2),
        (FreeMapMarkerAccess.Unlocked, false) => new("pin_free", 1),
        (_, true) => new("pin_pass_selected", 2),
        _ => new("pin_pass", 0)
    };
}
