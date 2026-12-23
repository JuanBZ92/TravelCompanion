using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public static class FileSystem
{
    public static string AppDataDirectory { get; set; } = null!;
}

public sealed record MobileSyncCheckResult(ApiCallStatus Status, MobileSyncStateDto? State, string? ETag, bool NotModified);

public sealed class TravelCompanionApiClient
{
    public Uri BaseAddress { get; } = new("https://test.invalid/");
    public event Func<Task>? ItineraryChanged;
    public Task NotifyItineraryChangedAsync() => ItineraryChanged!.Invoke();
    public required Func<string, CancellationToken, Task> LogoutAsync { get; init; }
    public required Func<string, CancellationToken, Task<IReadOnlyList<ReservationReminderDto>>> GetReservationRemindersAsync { get; init; }
    public Func<string, CancellationToken, Task<IReadOnlyList<FreeMapCityDto>?>> GetFreeMapCitiesAsync { get; set; } =
        (_, _) => throw new InvalidOperationException();
    public Task<FreeMapPreviewDto?> GetFreeMapCityAsync(string token, string slug, CancellationToken ct) => throw new InvalidOperationException();
    public Task<BuilderTripSetupDto?> GetBuilderTripSetupAsync(string token, CancellationToken ct) => throw new InvalidOperationException();
    public MobileSyncStateDto? State { get; set; }
    public Task<MobileSyncCheckResult> GetMobileSyncStateAsync(string token, string? etag, CancellationToken ct) =>
        Task.FromResult(new MobileSyncCheckResult(ApiCallStatus.Success, State, "test", false));
    public Task<SaveItineraryItemResponse?> SaveItineraryItemAsync(string token, SaveItineraryItemRequest request, CancellationToken ct) => throw new InvalidOperationException();
    public Task<IReadOnlyList<TravelPackageDto>> GetPackagesAsync(string? slug, string? token, CancellationToken ct) => throw new InvalidOperationException();
    public Task<TripScheduleDto?> GetScheduleAsync(string token, CancellationToken ct) => throw new InvalidOperationException();
    public MobileBootstrapDto? Bootstrap { get; set; }
    public Task<ApiCallResult<MobileBootstrapDto>> GetMobileBootstrapResultAsync(string token, string? slug, CancellationToken ct) =>
        Task.FromResult(ApiCallResult<MobileBootstrapDto>.Success(Bootstrap ?? throw new InvalidOperationException()));
}

public static class MainThread
{
    public static void BeginInvokeOnMainThread(Action action) => action();
    public static Task<T> InvokeOnMainThreadAsync<T>(Func<Task<T>> action) => action();
}
public static class AppInfo { public static void ShowSettingsUI() { } }
public static class ClientDiagnostics { public static void Record(string name, Exception exception) { } }
public sealed class LocalizationResourceManager
{
    public static LocalizationResourceManager Instance { get; } = new();
    public string this[string key] => key;
    public event EventHandler CultureChanged { add { } remove { } }
}
public sealed class Shell
{
    public static Shell Current { get; } = new();
    public Task DisplayAlertAsync(string title, string message, string cancel) => Task.CompletedTask;
    public Task<bool> DisplayAlertAsync(string title, string message, string accept, string cancel) => Task.FromResult(false);
}
public enum NetworkAccess { Internet }
public sealed class ConnectivityChangedEventArgs : EventArgs { public NetworkAccess NetworkAccess => NetworkAccess.Internet; }
public sealed class Connectivity
{
    public static Connectivity Current { get; } = new();
    public NetworkAccess NetworkAccess => NetworkAccess.Internet;
    public event EventHandler<ConnectivityChangedEventArgs> ConnectivityChanged { add { } remove { } }
}
public sealed class MobileDiscoverStore
{
    public void Invalidate() { }
    public Task ClearUserCacheAsync(Guid? user) => Task.CompletedTask;
    public Task<MobileDiscoverDto?> RefreshAsync(string token, string? slug, CancellationToken ct) => throw new InvalidOperationException();
}
public sealed class MobileTodayStore
{
    public Task ClearUserCacheAsync(Guid? user) => Task.CompletedTask;
    public Task InvalidateAllAsync() => Task.CompletedTask;
}
public static class TripDocumentStore { public static Task ClearPreviewsAsync() => Task.CompletedTask; }
public static class JournalPdfExporter { public static Task ClearAsync() => Task.CompletedTask; }
public static class ExpenseCsvExport { public static Task ClearAsync() => Task.CompletedTask; }
public sealed class FavoritesService { public Task ReplayAsync(CancellationToken ct) => throw new InvalidOperationException(); }
public sealed class JournalStore { public Task ReplayPendingAsync(CancellationToken ct) => throw new InvalidOperationException(); }
public sealed class ExpenseStore { public Task ReplayPendingAsync(CancellationToken ct) => throw new InvalidOperationException(); }
