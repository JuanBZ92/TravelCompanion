using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class ScheduleViewModel
{
    private bool IsCurrentLoad(long context, CancellationToken ct = default) =>
        !ct.IsCancellationRequested && context == _sessionService.ContextVersion;

    private bool IsCurrentDayAction(long context, Guid? trip, DateOnly date, CancellationToken ct = default) =>
        IsCurrentLoad(context, ct) && _sessionService.HasSession && _sessionService.HasKnownValidAccess
        && _overviewUserId == _sessionService.CurrentUserId && trip.HasValue && trip == _sessionService.CurrentTripId
        && trip == _tripId && trip == _overviewSchedule?.TripId && date == _selectedDate;

    private async Task RefreshTodayAfterScheduleUpdateAsync()
    {
        var context = _sessionService.ContextVersion;
        var schedule = _overviewSchedule;
        if (schedule is null || _selectedDate is not { } selectedDate) return;
        bool Current() => IsCurrentDayAction(context, schedule.TripId, selectedDate) && ReferenceEquals(schedule, _overviewSchedule);
        if (!Current()) return;
        try
        {
            // Do not join a Today request that started before the itinerary mutation.
            // Its valid but older response would hide the last saved recommendation.
            await _todayStore.InvalidateAllAsync();
            if (!Current()) return;
            var token = await _sessionService.GetTokenAsync();
            if (!Current() || string.IsNullOrWhiteSpace(token))
            {
                return;
            }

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
        var context = _sessionService.ContextVersion;
        OfflineStatus = string.Empty;
        if (!CanShowOfflineStatus || _tripId is not { } trip) return;
        bool IsCurrent() => version == _offlineStatusVersion && context == _sessionService.ContextVersion
            && trip == _tripId && CanShowOfflineStatus;
        try
        {
            var manifest = await _offlinePreparation.GetAsync();
            var cached = await _bootstrapStore.GetCachedAsync();
            var versions = await _syncStateStore.GetCachedStateAsync();
            if (!IsCurrent()) return;
            // The folder already offers preparation. In the itinerary, only remind
            // travelers about an unprepared trip when they actually lack a connection.
            if (!downloadFailed && manifest?.TripId != trip
                && Connectivity.Current.NetworkAccess == NetworkAccess.Internet) return;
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
