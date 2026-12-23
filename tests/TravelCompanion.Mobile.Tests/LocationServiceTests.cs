using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;

// Platform boundaries only. The permission policy and both geolocation paths are the real service.
public enum PermissionStatus { Unknown, Denied, Granted, Limited }
public static class Permissions
{
    public sealed class LocationWhenInUse;
    public static PermissionStatus Status;
    public static bool ShowRationale;
    public static int Requests;
    public static Func<Task<PermissionStatus>> Request = () => Task.FromResult(PermissionStatus.Denied);
    public static Task<PermissionStatus> CheckStatusAsync<T>() => Task.FromResult(Status);
    public static bool ShouldShowRationale<T>() => ShowRationale;
    public static async Task<PermissionStatus> RequestAsync<T>()
    {
        Requests++;
        return Status = await Request();
    }
}
public sealed class FeatureNotSupportedException : Exception;
public sealed class FeatureNotEnabledException : Exception;
public sealed class PermissionException : Exception;
public enum GeolocationAccuracy { Medium }
public sealed record GeolocationRequest(GeolocationAccuracy Accuracy, TimeSpan Timeout);
public sealed record Location(double Latitude, double Longitude, DateTimeOffset Timestamp);
public sealed class Geolocation
{
    public static Geolocation Default { get; set; } = new();
    public int Reads { get; private set; }
    public Location? Last { get; set; }
    public Func<Task<Location?>>? PendingReading { get; set; }
    public bool Disabled { get; set; }
    public Task<Location?> GetLastKnownLocationAsync() { Reads++; return Task.FromResult(Last); }
    public Task<Location?> GetLocationAsync(GeolocationRequest request, CancellationToken token)
    {
        Reads++;
        if (Disabled) throw new FeatureNotEnabledException();
        if (PendingReading is not null) return PendingReading();
        return Task.FromResult<Location?>(new(35, 139, DateTimeOffset.UtcNow));
    }
}

namespace TravelCompanion.Mobile.Tests
{
    [Collection("Free map session")]
    public sealed class LocationServiceTests : IDisposable
    {
        private readonly Shell _shell = Shell.Current;
        private readonly LocationService _service = new(NullLogger<LocationService>.Instance);
        private readonly string _language = LocalizationResourceManager.Instance.CurrentCulture.Name;
        private int _dialogs;
        private bool _accept;

        public LocationServiceTests()
        {
            Permissions.Status = PermissionStatus.Denied;
            Permissions.Requests = 0;
            Permissions.ShowRationale = false;
            Geolocation.Default = new();
            AppInfo.SettingsOpened = 0;
            Shell.Current = new() { Confirm = () => { _dialogs++; return Task.FromResult(_accept); } };
        }

        public void Dispose()
        {
            Shell.Current = _shell;
            Permissions.Request = () => Task.FromResult(PermissionStatus.Denied);
            LocalizationResourceManager.Instance.SetCulture(_language);
        }

        [Fact]
        public async Task Denied_passive_reads_never_prompt_or_read_the_sensor_even_after_restart()
        {
            await _service.GetCurrentLocationAsync();
            Assert.Equal(1, Permissions.Requests);
            var dialogs = _dialogs;
            var restarted = new LocationService(NullLogger<LocationService>.Instance);
            foreach (var service in new[] { _service, _service, restarted })
            {
                Assert.Null(await service.GetLastKnownLocationAsync());
                Assert.Null(await service.GetCurrentLocationIfGrantedAsync());
            }
            Assert.Equal(0, Geolocation.Default.Reads);
            Assert.Equal(dialogs, _dialogs);
            Assert.Equal(1, Permissions.Requests);
        }

        [Fact]
        public async Task Concurrent_choices_share_at_most_one_prompt_and_grant_can_later_be_revoked()
        {
            var reply = new TaskCompletionSource<PermissionStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
            Permissions.Request = () => reply.Task;
            var pending = _service.GetCurrentLocationAsync();
            Assert.Null(await _service.GetCurrentLocationAsync().WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.Null(await _service.GetCurrentLocationIfGrantedAsync());
            Assert.Equal(1, Permissions.Requests);
            reply.SetResult(PermissionStatus.Granted);
            Assert.NotNull(await pending);
            Assert.Equal(2, Geolocation.Default.Reads);
            Geolocation.Default.Last = new(35, 139, DateTimeOffset.UtcNow);
            Assert.NotNull(await _service.GetLastKnownLocationAsync());
            Permissions.Status = PermissionStatus.Denied;
            Assert.Null(await _service.GetLastKnownLocationAsync());
            Assert.Null(await _service.GetCurrentLocationIfGrantedAsync());
            Assert.Equal(3, Geolocation.Default.Reads);
            Assert.Equal(1, Permissions.Requests);
        }

        [Theory]
        [InlineData("es", "Abrir ajustes", true)]
        [InlineData("en-US", "Open settings", false)]
        public async Task Settings_require_explicit_confirmation(string culture, string label, bool accept)
        {
            LocalizationResourceManager.Instance.SetCulture(culture);
            Assert.Equal(label, LocalizationResourceManager.Instance["LocationOpenSettings"]);
            _accept = accept;
            Assert.Null(await _service.GetCurrentLocationAsync());
            Assert.Equal(1, _dialogs);
            Assert.Equal(accept ? 1 : 0, AppInfo.SettingsOpened);
        }

        [Fact]
        public async Task Cancelled_rationale_and_disabled_provider_return_without_another_prompt()
        {
            Permissions.ShowRationale = true;
            Assert.Null(await _service.GetCurrentLocationAsync());
            Assert.Equal(1, _dialogs);
            Permissions.Status = PermissionStatus.Granted;
            Geolocation.Default.Disabled = true;
            Assert.Null(await _service.GetCurrentLocationAsync());
            Assert.Equal(0, Permissions.Requests);
            Assert.Equal(0, AppInfo.SettingsOpened);
        }
    }
}
