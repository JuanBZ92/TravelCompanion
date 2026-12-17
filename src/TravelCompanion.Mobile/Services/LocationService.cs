using Microsoft.Extensions.Logging;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed class LocationService(ILogger<LocationService> logger) : ILocationService
{
    private static readonly TimeSpan LocationTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LastKnownMaximumAge = TimeSpan.FromMinutes(5);
    private readonly SemaphoreSlim _permissionPrompt = new(1, 1);
    private int _requests;

    public Task<GeoPointDto?> GetLastKnownLocationAsync(CancellationToken cancellationToken = default) =>
        ResolveAsync(lastOnly: true, requestPermission: false, cancellationToken);

    public Task<GeoPointDto?> GetCurrentLocationIfGrantedAsync(CancellationToken cancellationToken = default) =>
        ResolveAsync(lastOnly: false, requestPermission: false, cancellationToken);

    public Task<GeoPointDto?> GetCurrentLocationAsync(CancellationToken cancellationToken = default) =>
        ResolveAsync(lastOnly: false, requestPermission: true, cancellationToken);

    private static bool Granted(PermissionStatus status) => status is PermissionStatus.Granted or PermissionStatus.Limited;

    private async Task<bool> RequestPermissionAsync(CancellationToken ct)
    {
        // A second action must not queue another dialog after the first denial.
        if (!await _permissionPrompt.WaitAsync(0, ct)) return false;
        try
        {
            var text = LocalizationResourceManager.Instance;
            if (Permissions.ShouldShowRationale<Permissions.LocationWhenInUse>()
                && !await Shell.Current.DisplayAlertAsync(text["LocationRationaleTitle"], text["LocationRationaleMessage"],
                    text["LocationRationaleOk"], text["CommonCancel"])) return false;
            ct.ThrowIfCancellationRequested();
            logger.LogInformation("Location permission request {Count} after explicit selection.", ++_requests);
            var status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
            ct.ThrowIfCancellationRequested();
            if (Granted(status)) return true;
            if (!Permissions.ShouldShowRationale<Permissions.LocationWhenInUse>()
                && await Shell.Current.DisplayAlertAsync(text["LocationRationaleTitle"], text["LocationDeniedHelp"],
                    text["LocationOpenSettings"], text["CommonCancel"]) && !ct.IsCancellationRequested)
                AppInfo.ShowSettingsUI();
            return false;
        }
        finally { _permissionPrompt.Release(); }
    }

    private async Task<GeoPointDto?> ResolveAsync(bool lastOnly, bool requestPermission, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
            cancellationToken.ThrowIfCancellationRequested();
            if (!Granted(status) && (!requestPermission || !await RequestPermissionAsync(cancellationToken))) return null;

            var lastKnownLocation = await Geolocation.Default.GetLastKnownLocationAsync();
            cancellationToken.ThrowIfCancellationRequested();
            if (lastKnownLocation is not null && lastKnownLocation.Timestamp >= DateTimeOffset.UtcNow.Subtract(LastKnownMaximumAge))
                return ToGeoPoint(lastKnownLocation);
            if (lastOnly) return null;

            if (!Granted(await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>())) return null;
            cancellationToken.ThrowIfCancellationRequested();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(LocationTimeout);
            var currentLocation = await Geolocation.Default.GetLocationAsync(
                new GeolocationRequest(GeolocationAccuracy.Medium, LocationTimeout),
                timeoutCts.Token);

            cancellationToken.ThrowIfCancellationRequested();
            return currentLocation is null ? null : ToGeoPoint(currentLocation);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or FeatureNotEnabledException or PermissionException)
        {
            logger.LogInformation("Location unavailable ({Reason}).", ex.GetType().Name);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogWarning("Unable to resolve current location ({Reason}).", ex.GetType().Name);
            return null;
        }
    }

    private static GeoPointDto ToGeoPoint(Location location)
    {
        return new GeoPointDto(
            (decimal)location.Latitude,
            (decimal)location.Longitude);
    }
}
