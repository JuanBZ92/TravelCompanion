using TravelCompanion.Shared.Dtos;
using static TravelCompanion.Mobile.Services.AnalyticsConsentService;

namespace TravelCompanion.Mobile.Services;

public sealed class ProductAnalyticsQueueService(
    TravelCompanionApiClient api,
    AuthSessionService sessions,
    OfflineCacheService cache,
    AnalyticsConsentService consent) : IDisposable
{
    private const int MaximumQueuedEvents = 200;
    private const int MaximumBatchSize = 50;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _consentWrites = new(1, 1);
    private readonly object _deliveryLock = new();
    private (Snapshot Permission, CancellationTokenSource Cancellation)? _delivery;
    private bool _started;

    private static string CacheKey(Guid userId) => $"product-analytics-queue-{userId:N}";

    public void Start()
    {
        if (_started) return;
        _started = true;
        sessions.StateChanged += OnSessionChanged;
        Connectivity.Current.ConnectivityChanged += OnConnectivityChanged;
        _ = RetryWithdrawalAsync();
    }

    public void Dispose()
    {
        if (!_started) return;
        _started = false;
        sessions.StateChanged -= OnSessionChanged;
        Connectivity.Current.ConnectivityChanged -= OnConnectivityChanged;
    }

    private void OnSessionChanged(object? sender, EventArgs args)
    {
        CancelObsoleteDelivery();
        _ = RetryWithdrawalAsync();
    }

    private void CancelObsoleteDelivery()
    {
        lock (_deliveryLock)
        {
            if (_delivery is { } send && !consent.IsCurrent(send.Permission))
                send.Cancellation.Cancel();
        }
    }

    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs args)
    {
        if (args.NetworkAccess == NetworkAccess.Internet) _ = RetryWithdrawalAsync();
    }

    public async Task<bool> SetConsentAsync(bool granted)
    {
        if (consent.BeginChange(granted) is not { } pending)
        {
            // A new opt-in must follow acknowledgement of the previous withdrawal.
            await RetryWithdrawalAsync().ConfigureAwait(false);
            return false;
        }
        return await SynchronizeAsync(pending, granted).ConfigureAwait(false);
    }

    public async Task RetryWithdrawalAsync()
    {
        if (consent.Capture() is { Choice.State: Status.WithdrawalPending } pending)
            await SynchronizeAsync(pending, false).ConfigureAwait(false);
    }

    internal void ApplyProfile(Snapshot snapshot, bool granted)
    {
        if (consent.ApplyProfile(snapshot, granted) && !granted)
            _ = DiscardAsync(snapshot.UserId);
    }

    private async Task<bool> SynchronizeAsync(Snapshot pending, bool granted)
    {
        // A slow cache or an HTTP send must not defer notifying the server.
        var discard = DiscardAsync(pending.UserId);
        await _consentWrites.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!consent.IsCurrent(pending)) return false;
            var token = await sessions.GetTokenAsync().ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(token) || !consent.IsCurrent(pending)) return false;
            if (!await api.UpdateAnalyticsConsentAsync(token, granted).ConfigureAwait(false)) return false;
            return consent.Acknowledge(pending, granted);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException
            or System.Net.WebException or TimeoutException)
        {
            return false;
        }
        finally
        {
            _consentWrites.Release();
            await discard.ConfigureAwait(false);
        }
    }

    private async Task DiscardAsync(Guid owner)
    {
        CancelObsoleteDelivery();
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            // A later grant has its own revision. Never delete its new events.
            if (consent.Capture() is { Choice.State: Status.Granted } current && current.UserId == owner) return;
            await cache.DeleteAsync(CacheKey(owner)).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A surviving file is unusable without its original consent revision.
        }
        finally { _gate.Release(); }
    }

    public Task EnqueueAndFlushAsync(ProductAnalyticsEventDto analyticsEvent, CancellationToken cancellationToken = default) =>
        consent.Capture() is { Choice.State: Status.Granted } permission
            ? EnqueueAndFlushAsync(permission, analyticsEvent, cancellationToken) : Task.CompletedTask;

    internal async Task EnqueueAndFlushAsync(Snapshot permission, ProductAnalyticsEventDto analyticsEvent,
        CancellationToken cancellationToken)
    {
        if (!analyticsEvent.BehaviorConsent || permission.Choice.State != Status.Granted || !consent.IsCurrent(permission)) return;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!consent.IsCurrent(permission)) return;
            var queued = await ReadQueueAsync(permission, cancellationToken).ConfigureAwait(false);
            if (!consent.IsCurrent(permission)) return;
            if (queued.All(item => item.EventId != analyticsEvent.EventId))
            {
                queued.Add(analyticsEvent);
                if (queued.Count > MaximumQueuedEvents) queued.RemoveRange(0, queued.Count - MaximumQueuedEvents);
                await SaveQueueAsync(permission, queued, cancellationToken).ConfigureAwait(false);
            }
        }
        finally { _gate.Release(); }

        await FlushAsync(permission, cancellationToken).ConfigureAwait(false);
    }

    public Task FlushAsync(CancellationToken cancellationToken = default) =>
        consent.Capture() is { Choice.State: Status.Granted } permission
            ? FlushAsync(permission, cancellationToken) : RetryWithdrawalAsync();

    private async Task FlushAsync(Snapshot permission, CancellationToken cancellationToken)
    {
        if (!consent.IsCurrent(permission)) return;
        var token = await sessions.GetTokenAsync().ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(token) || !consent.IsCurrent(permission)) return;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!consent.IsCurrent(permission)) return;
            var queued = await ReadQueueAsync(permission, cancellationToken).ConfigureAwait(false);
            if (queued.Count == 0) return;
            var batch = queued.Take(MaximumBatchSize).ToList();
            using var delivery = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            lock (_deliveryLock)
            {
                if (!consent.IsCurrent(permission)) return;
                _delivery = (permission, delivery);
            }
            try
            {
                if (!await api.SendProductAnalyticsBatchAsync(token, batch, delivery.Token).ConfigureAwait(false)) return;
            }
            catch (HttpRequestException) { return; }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return; }
            finally { lock (_deliveryLock) _delivery = null; }

            if (!consent.IsCurrent(permission)) return;
            queued.RemoveRange(0, batch.Count);
            if (queued.Count == 0) await cache.DeleteAsync(CacheKey(permission.UserId)).ConfigureAwait(false);
            else await SaveQueueAsync(permission, queued, cancellationToken).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    private async Task<List<ProductAnalyticsEventDto>> ReadQueueAsync(Snapshot permission, CancellationToken ct)
    {
        var cached = await cache.GetAsync<PendingBatch>(CacheKey(permission.UserId), ct).ConfigureAwait(false);
        return cached?.Value.Revision == permission.Choice.Revision ? cached.Value.Events.ToList() : [];
    }

    private Task SaveQueueAsync(Snapshot permission, List<ProductAnalyticsEventDto> events, CancellationToken ct) =>
        cache.SaveAsync(CacheKey(permission.UserId), new PendingBatch(permission.Choice.Revision, events), ct);

    private sealed record PendingBatch(Guid Revision, List<ProductAnalyticsEventDto> Events);
}
