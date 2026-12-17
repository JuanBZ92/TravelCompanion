using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public interface ILocationService
{
    Task<GeoPointDto?> GetLastKnownLocationAsync(CancellationToken cancellationToken = default);
    Task<GeoPointDto?> GetCurrentLocationIfGrantedAsync(CancellationToken cancellationToken = default);
    // Only for an explicit choice of the device as the origin.
    Task<GeoPointDto?> GetCurrentLocationAsync(CancellationToken cancellationToken = default);
}
