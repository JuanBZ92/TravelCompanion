using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

// Keep only the navigation state. Places and access grants are read again on return.
internal sealed record DayNearbySelection(long Version, Guid Trip, int Revision, DateOnly Date,
    string City, DayGap? Gap, ExploreFilter Filter, Guid? FirstVisiblePlace = null);

public sealed partial class ScheduleViewModel
{
    private int _directionsRequest;
    private bool CanUseSelectedDay => IsOverviewCurrent && DayMapMarker.CanRead(_sessionService)
        && SelectedDayFilter is { IsLocked: false } day && day.Date == _selectedDate;

    internal DayNearbySelection? NearbySelection(DayGap? gap = null)
    {
        if (!CanUseSelectedDay || _overviewSchedule is not { } schedule || SelectedDayFilter is not { } day
            || gap is not null && DateOnly.FromDateTime(gap.Start) != day.Date) return null;
        return new(_sessionService.ContextVersion, schedule.TripId, schedule.Revision, day.Date,
            day.City, gap, ExploreFilter.All);
    }

    internal DayNearbySelection? ResolveNearbySelection(DayNearbySelection previous, IReadOnlyList<AgendaRow> agenda)
    {
        if (NearbySelection(previous.Gap) != (previous with { Filter = ExploreFilter.All, FirstVisiblePlace = null })) return null;
        if (previous.Gap is not { } gap) return previous;
        // Today's opening time can advance while the detail page is on screen.
        var current = agenda.Select(row => row.Gap).FirstOrDefault(candidate => candidate is not null
            && candidate.Period == gap.Period && candidate.End == gap.End && candidate.Start >= gap.Start);
        return current is null ? null : previous with { Gap = current };
    }

    public Task OpenNearbyAssistantAsync(DayGap? gap)
    {
        if (!CanUseSelectedDay || !_sessionService.CanUseAssistant || _overviewSchedule is not { } schedule
            || SelectedDayFilter is not { } day || _overviewUserId is not { } user) return Task.CompletedTask;
        var route = new NearbyAssistantRoute(_sessionService.ContextVersion, user, schedule.TripId,
            schedule.Revision, day.Date, day.City, gap);
        if (route.Resolve(_sessionService, schedule, DateTimeOffset.UtcNow) is null)
        {
            ErrorMessage = LocalizationResourceManager.Instance["RevNearbyChanged"];
            return Task.CompletedTask;
        }
        return Shell.Current.GoToAsync("assistant", new ShellNavigationQueryParameters { ["NearbyRoute"] = route });
    }

    public bool CanOpenStayMap => CanUseSelectedDay && _selectedHotelBase is { } hotel
        && RouteDirectionsUri.HasDestination(hotel);

    [RelayCommand]
    private Task OpenStayMapAsync(CancellationToken ct)
    {
        if (!CanOpenStayMap || _selectedHotelBase is not { } hotel) return Task.CompletedTask;
        return OpenDirectionsAsync(current => RouteDirectionsUri.ForHotel(hotel, current),
            () => hotel == _selectedHotelBase, ct);
    }

    [RelayCommand]
    private Task DirectionsAsync(ScheduleItemDto? item, CancellationToken ct)
    {
        if (item is null || !CanUseSelectedDay || !IsVisibleStop(item)
            || !DayStops.Any(s => ReferenceEquals(s.Item, item) && s.HasDestination)) return Task.CompletedTask;
        ActiveStopId = item.Id;
        return OpenDirectionsAsync(current => RouteDirectionsUri.ForStop(item, current),
            () => ActiveStopId == item.Id && IsVisibleStop(item), ct);
    }

    private async Task OpenDirectionsAsync(Func<GeoPointDto?, Uri> destination, Func<bool> sameDestination,
        CancellationToken ct)
    {
        var request = ++_directionsRequest;
        var version = _sessionService.ContextVersion;
        var date = _selectedDate;
        var schedule = _overviewSchedule;
        bool Current() => !ct.IsCancellationRequested && request == _directionsRequest
            && version == _sessionService.ContextVersion && date == _selectedDate
            && ReferenceEquals(schedule, _overviewSchedule) && CanUseSelectedDay && sameDestination();
        if (!Current()) return;
        ErrorMessage = null;
        // A selected stop is a destination, never evidence of the traveler's current position.
        // Without an existing location grant, Maps can ask for its own origin.
        var current = await _locationService.GetCurrentLocationIfGrantedAsync(ct);
        if (!Current()) return;
        try
        {
            if (await GoogleMapsLauncher.OpenDirectionsAsync(destination(current))) return;
        }
        catch (Exception) { /* Handle unsupported devices the same as a declined launch. */ }
        if (Current()) ErrorMessage = LocalizationResourceManager.Instance["RevAgendaNoMap"];
    }
}
