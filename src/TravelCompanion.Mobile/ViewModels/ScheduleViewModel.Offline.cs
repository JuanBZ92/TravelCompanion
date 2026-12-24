using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class ScheduleViewModel
{
    private bool IsCurrentLoad(long context, CancellationToken ct = default) =>
        !ct.IsCancellationRequested && context == _sessionService.ContextVersion;

    private string? _todayLoadNotice;

    private void ClearTodayLoadNotice()
    {
        if (_todayLoadNotice is not null && StatusMessage == _todayLoadNotice) StatusMessage = null;
        _todayLoadNotice = null;
    }

    private async Task LoadTodayForSelectedDateAsync(
        string token, bool forceRefresh, CancellationToken cancellationToken)
    {
        if (_selectedDate is not { } date) return;
        var context = _sessionService.ContextVersion;
        var schedule = _overviewSchedule;
        bool Current() => IsCurrentLoad(context, cancellationToken) && ReferenceEquals(schedule, _overviewSchedule)
            && _selectedDate == date && _tripId == _sessionService.CurrentTripId;

        var cached = await _todayStore.GetCachedAsync(date, cancellationToken);
        if (!Current()) return;
        ClearTodayLoadNotice();
        if (cached is not null) ApplyToday(cached.Value);
        else CompleteTodayLoadingWithScheduleFallback();

        if (!forceRefresh && _todayStore.HasFreshSnapshot(date))
        {
            await PromptForNearbyVisitAsync(token, cancellationToken);
            return;
        }

        // A versions check can invalidate Today while the first post-redemption
        // bootstrap is on screen. Retry that read once, never the redemption.
        for (var attempt = 0; attempt < 2 && Current(); attempt++)
        {
            var generation = _todayStore.Generation;
            ApiCallResult<TodayDto> result;
            try
            {
                result = await _todayStore.RefreshResultAsync(token, date, null, cancellationToken);
            }
            catch (Exception ex) when (IsConnectionError(ex))
            {
                result = ApiCallResult<TodayDto>.TransientFailure();
            }

            if (!Current()) return;
            if (result.IsUnauthorized)
            {
                _sessionService.Clear();
                await Shell.Current.GoToAsync("//login");
                return;
            }
            if (_todayStore.Generation != generation)
            {
                // Discard both cancelled reads and late replies from the old snapshot.
                await Task.Yield();
                continue;
            }
            if (result.Value is { } today && today.Date == date)
            {
                ClearTodayLoadNotice();
                ApplyToday(today);
                await PromptForNearbyVisitAsync(token, cancellationToken);
            }
            else if (result.Status == ApiCallStatus.TransientFailure)
            {
                var resources = LocalizationResourceManager.Instance;
                _todayLoadNotice = cached is null
                    ? resources["AssistantOfflineStatusNoCache"]
                    : string.Format(resources["AssistantOfflineStatusWithCache"], LastUpdatedMessage).Trim();
                StatusMessage = _todayLoadNotice;
            }
            return;
        }
    }

    private async Task RefreshTodayAfterScheduleUpdateAsync()
    {
        var context = _sessionService.ContextVersion;
        var schedule = _overviewSchedule;
        bool Current() => IsCurrentLoad(context) && ReferenceEquals(schedule, _overviewSchedule);
        try
        {
            // Do not join a Today request that started before the itinerary mutation.
            // Its valid but older response would hide the last saved recommendation.
            await _todayStore.InvalidateAllAsync();
            if (!Current()) return;
            var token = await _sessionService.GetTokenAsync();
            if (!Current() || string.IsNullOrWhiteSpace(token) || !_selectedDate.HasValue)
            {
                return;
            }

            var selectedDate = _selectedDate.Value;
            var result = await _todayStore.RefreshResultAsync(
                token,
                selectedDate,
                null,
                CancellationToken.None);
            if (!Current()) return;
            if (result.IsUnauthorized)
            {
                _sessionService.Clear();
                await Shell.Current.GoToAsync("//login");
                return;
            }

            if (result.Value is { } today && _selectedDate == selectedDate)
            {
                ApplyToday(today);
            }
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            _logger.LogWarning(
                "Today refresh after schedule update failed ({ErrorType}); keeping the updated schedule visible.",
                ex.GetType().Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Unexpected Today refresh failure after schedule update; keeping the updated schedule visible.");
        }
    }

    private string _offlineStatus = string.Empty;
    private int _offlineStatusVersion;
    private string? _offlineStatusLanguage;

    // On returning from Account the agenda can be visible before the asynchronous refresh.
    internal void ClearStaleOfflineStatus()
    {
        if (_offlineStatus.Length > 0 && (!CanShowOfflineStatus
            || _offlineStatusLanguage != LocalizationResourceManager.Instance.CurrentCulture.Name))
            OfflineStatus = string.Empty;
    }

    public string OfflineStatus
    {
        get => _offlineStatus;
        private set { if (SetProperty(ref _offlineStatus, value)) OnPropertyChanged(nameof(ShowOfflineStatus)); }
    }

    public string OfflineScope => LocalizationResourceManager.Instance["OfflineScope"];
    private bool CanShowOfflineStatus => _sessionService.HasSession && !_sessionService.IsFreeMapPreview
        && _sessionService.HasKnownValidAccess && _tripId.HasValue && _tripId == _sessionService.CurrentTripId
        && _overviewUserId == _sessionService.CurrentUserId;
    public bool ShowOfflineStatus => CanShowOfflineStatus && OfflineStatus.Length > 0;

    public Task UpdateOfflineStatusAsync() => ReadOfflineStatusAsync(downloadFailed: false);

    private async Task ReadOfflineStatusAsync(bool downloadFailed)
    {
        var version = ++_offlineStatusVersion;
        var language = LocalizationResourceManager.Instance.CurrentCulture.Name;
        var context = _sessionService.ContextVersion;
        OfflineStatus = string.Empty;
        if (!CanShowOfflineStatus || _tripId is not { } trip) return;
        bool IsCurrent() => version == _offlineStatusVersion && context == _sessionService.ContextVersion
            && trip == _tripId && CanShowOfflineStatus && language == LocalizationResourceManager.Instance.CurrentCulture.Name;
        try
        {
            var manifest = await _offlinePreparation.GetAsync();
            var cached = await _bootstrapStore.GetCachedAsync();
            var versions = await _syncStateStore.GetCachedStateAsync();
            if (!IsCurrent()) return;
            _offlineStatusLanguage = language;
            // An interrupted manifest already explains the failure, including the last date and pending resources.
            if (!downloadFailed || manifest is { IsComplete: false } && manifest.TripId == trip)
                OfflineStatus = TripPreparationProgress.DescribeOffline(trip, cached?.Value.Schedule, manifest,
                    versions?.CatalogVersion, _sessionService.HasCuratedDocs ? versions?.DocumentsVersion : null);
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            _logger.LogWarning("Offline preparation status unavailable ({ErrorType}).", error.GetType().Name);
        }
        if (downloadFailed && IsCurrent() && !ShowOfflineStatus)
            ErrorMessage = LocalizationResourceManager.Instance["OfflineIncomplete"];
    }

    [RelayCommand]
    private Task DownloadOfflineAsync() => LoadAsync(async ct =>
    {
        if (_sessionService.IsFreeMapPreview)
        { await PaywallNavigation.OpenAsync(PaywallEntryPoint.Offline, limitReached: true); return; }
        var context = _sessionService.ContextVersion;
        var failed = false;
        try
        {
            await _offlinePreparation.PrepareAsync(ct);
            var cached = await _bootstrapStore.GetCachedAsync(cancellationToken: ct);
            if (cached is not null && context == _sessionService.ContextVersion && CanShowOfflineStatus)
                ApplyBootstrapSchedule(cached.Value);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested && IsConnectionError(exception))
        { failed = true; }
        finally
        {
            if (context == _sessionService.ContextVersion) await ReadOfflineStatusAsync(failed);
        }
    });
}
