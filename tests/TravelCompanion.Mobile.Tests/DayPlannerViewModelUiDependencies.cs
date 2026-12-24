using TravelCompanion.Shared.Dtos;

// Platform boundaries only. Tests execute the production planner ViewModel, client and store.
public enum NetworkAccess { None, Internet }
public sealed class ConnectivityChangedEventArgs(NetworkAccess access) : EventArgs
{
    public NetworkAccess NetworkAccess => access;
}
public static class Connectivity
{
    public static ConnectivityState Current { get; } = new();
    public sealed class ConnectivityState
    {
        public NetworkAccess NetworkAccess { get; set; } = NetworkAccess.Internet;
        public event EventHandler<ConnectivityChangedEventArgs>? ConnectivityChanged;
        public void Notify(NetworkAccess access) => ConnectivityChanged?.Invoke(this, new(access));
    }
}
public sealed record Color(string Value)
{
    public static Color FromArgb(string value) => new(value);
}
public static class Colors { public static Color White { get; } = new("#FFFFFF"); }
public sealed class ShellNavigationQueryParameters : Dictionary<string, object>;
public class Shell
{
    public static Shell Current { get; set; } = new();
    public TestModalNavigation Navigation { get; } = new();
    public List<(string Route, ShellNavigationQueryParameters Parameters)> Navigations { get; } = [];
    public Task GoToAsync(string route, ShellNavigationQueryParameters parameters)
    { Navigations.Add((route, parameters)); return Task.CompletedTask; }
    public Task GoToAsync(string route) => GoToAsync(route, new());
    public Task GoToAsync(string route, Dictionary<string, object> parameters)
    {
        var query = new ShellNavigationQueryParameters();
        foreach (var pair in parameters) query.Add(pair.Key, pair.Value);
        return GoToAsync(route, query);
    }
    public Func<string, string[], Task<string>> SelectAction { get; set; } = (_, _) => Task.FromResult("Cancel");
    public Task<string> DisplayActionSheetAsync(string title, string cancel, string? destruction, params string[] buttons) => SelectAction(title, buttons);
    public Task DisplayAlertAsync(string title, string message, string cancel) => Task.CompletedTask;
    public Func<Task<bool>> Confirm { get; set; } = () => Task.FromResult(false);
    public Task<bool> DisplayAlertAsync(string title, string message, string accept, string cancel) => Confirm();
    public Func<string, Task<string?>> Prompt { get; set; } = _ => Task.FromResult<string?>(null);
    public Task<string?> DisplayPromptAsync(string title, string message, string accept = "OK", string cancel = "Cancel",
        string? placeholder = null, int maxLength = -1, object? keyboard = null, string initialValue = "") => Prompt(title);
}
public static class Clipboard { public static Task SetTextAsync(string text) => Task.CompletedTask; }
public sealed class TestModalNavigation
{
    public List<object> Modals { get; } = [];
    public IReadOnlyList<object> NavigationStack { get; } = [];
    public Task PopToRootAsync(bool animated = true) => Task.CompletedTask;
    public Task PushModalAsync(object page, bool animated = true) { Modals.Add(page); return Task.CompletedTask; }
    public Task PopModalAsync(bool animated = true) { if (Modals.Count > 0) Modals.RemoveAt(Modals.Count - 1); return Task.CompletedTask; }
}
public static class SemanticScreenReader
{
    public static ScreenReader Default { get; } = new();
    public sealed class ScreenReader { public void Announce(string? message) { } }
}

namespace TravelCompanion.Mobile.Pages
{
    public sealed class DayConflictPage;
    public sealed class DayPlanProposalPage;
    public sealed class RecommendationDetailPage
    {
        public Task ShowTimeSheetAsync(TravelCompanion.Shared.Dtos.RecommendationDto place) => Task.CompletedTask;
    }
    public sealed class TripReviewPage;
    public sealed class DocsPage;
}

namespace TravelCompanion.Mobile.Services
{
    public interface ILocalReservationNotifications
    {
        bool PreviewOnly => false;
        Task<bool> RequestPermissionAsync();
        Task ReplaceAsync(IReadOnlyList<ReservationReminderDto> reminders);
        Task ShowTestAsync(string title, string body);
    }
    public sealed class MobileTodayStore
    {
        public int Invalidations { get; private set; }
        public long Generation => Invalidations;
        public TodayDto? CachedDay { get; set; }
        public bool Fresh { get; set; }
        public bool HasFreshSnapshot(DateOnly date) => Fresh && CachedDay?.Date == date;
        public Task<OfflineCacheResult<TodayDto>?> GetCachedAsync(DateOnly date, CancellationToken ct) =>
            Task.FromResult(CachedDay?.Date == date
                ? new OfflineCacheResult<TodayDto>(CachedDay, DateTimeOffset.UtcNow)
                : null);
        public Task InvalidateAllAsync() { Invalidations++; return Task.CompletedTask; }
        public Func<DateOnly, Task<ApiCallResult<TodayDto>>> Refresh { get; set; } = _ => throw new NotSupportedException();
        public Task<ApiCallResult<TodayDto>> RefreshResultAsync(string token, DateOnly date, GeoPointDto? location, CancellationToken ct) =>
            Refresh(date);
    }
    public sealed class MobileBootstrapStore
    {
        public int InvalidationCount { get; private set; }
        public MobileBootstrapDto? Value { get; set; }
        public UserEntitlementsDto? CurrentEntitlements => Value?.Entitlements;
        public bool HasFreshSnapshot() => Value is not null;
        public Func<CancellationToken, Task<OfflineCacheResult<MobileBootstrapDto>?>>? ReadCached { get; set; }
        public int RefreshRequests { get; private set; }
        public Func<string, CancellationToken, Task<MobileBootstrapDto?>>? Refresh { get; set; }
        public Task<OfflineCacheResult<MobileBootstrapDto>?> GetCachedAsync(
            string? destinationSlug = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ReadCached is not null) return ReadCached(cancellationToken);
            return Task.FromResult(Value is null ? null : new OfflineCacheResult<MobileBootstrapDto>(Value, DateTimeOffset.UtcNow));
        }
        public void Invalidate() => InvalidationCount++;
        public async Task<(TripScheduleDto? Schedule, IReadOnlyList<RecommendationDto> Recommendations,
            DateTimeOffset SavedAt)?> GetCachedTripAsync(CancellationToken ct = default)
        {
            var cached = await GetCachedAsync(cancellationToken: ct);
            return cached is null ? null : (cached.Value.Schedule, cached.Value.Recommendations, cached.SavedAt);
        }
        public Task<bool> RebindTripAsync(TripScheduleDto schedule, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> ReplaceScheduleAsync(TripScheduleDto schedule, CancellationToken ct) => Task.FromResult(true);
        public Action<ScheduleItemDto, int>? OnScheduleItemUpdated { get; set; }
        public Task<bool> UpsertScheduleItemAsync(ScheduleItemDto item, int revision, CancellationToken ct)
        {
            OnScheduleItemUpdated?.Invoke(item, revision);
            return Task.FromResult(true);
        }
        public List<(long Version, int? Revision)> Confirmations { get; } = [];
        public List<(IReadOnlyList<ScheduleItemDto> Items, int? Revision)> Updates { get; } = [];
        public Task<bool> UpsertScheduleItemsAsync(IReadOnlyList<ScheduleItemDto> items, int? revision = null,
            CancellationToken ct = default)
        {
            Updates.Add((items, revision));
            return Task.FromResult(items.Count > 0 && Value?.Schedule?.Revision + 1 == revision);
        }
        public async Task ApplyConfirmedAsync(long version, int? revision, Func<Task<bool>> apply)
        {
            Confirmations.Add((version, revision));
            if (!await apply()) Invalidate();
        }
        public async Task<ApiCallResult<MobileBootstrapDto>> RefreshResultAsync(string token, string? destinationSlug = null,
            CancellationToken cancellationToken = default)
        {
            var value = await RefreshAsync(token, destinationSlug, cancellationToken);
            return value is null ? ApiCallResult<MobileBootstrapDto>.TransientFailure() : ApiCallResult<MobileBootstrapDto>.Success(value);
        }
        public Task<MobileBootstrapDto?> RefreshAsync(string token, string? destinationSlug = null,
            CancellationToken cancellationToken = default)
        {
            RefreshRequests++;
            cancellationToken.ThrowIfCancellationRequested();
            return Refresh?.Invoke(token, cancellationToken) ?? Task.FromResult(Value);
        }
    }
    public static class PaywallNavigation
    {
        public static Task OpenAsync(PaywallEntryPoint entryPoint, bool limitReached = false) =>
            Shell.Current.GoToAsync("pass", new() { ["EntryPoint"] = entryPoint });
    }
}
