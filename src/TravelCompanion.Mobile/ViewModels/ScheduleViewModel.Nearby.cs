using System.Diagnostics;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

// Keep only the navigation state. Places and access grants are read again on return.
internal sealed record DayNearbySelection(long Version, Guid Trip, int Revision, DateOnly Date,
    string City, DayGap? Gap, ExploreFilter Filter, Guid? FirstVisiblePlace = null, string Query = "");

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
        if (NearbySelection(previous.Gap) != (previous with { Filter = ExploreFilter.All, FirstVisiblePlace = null, Query = "" })) return null;
        if (previous.Gap is not { } gap) return previous;
        if (gap.HasPlans && ContainsPeriod(agenda, gap)) return previous;
        // Today's opening time can advance while the detail page is on screen.
        var current = agenda.Select(row => row.Gap).FirstOrDefault(candidate => candidate is not null
            && candidate.Period == gap.Period && candidate.End == gap.End && candidate.Start >= gap.Start);
        return current is null ? null : previous with { Gap = current };
    }

    // A filled period is still a valid starting point for a search, even with no free interval.
    internal static bool ContainsPeriod(IReadOnlyList<AgendaRow> agenda, DayGap gap)
    {
        if (!gap.HasPlans) return agenda.Any(row => row.Gap == gap);
        var date = DateOnly.FromDateTime(gap.Start);
        // A commitment starting in an earlier period can also occupy part of this one.
        return agenda.Any(row => row.Gap is { HasPlans: true } occupied
            ? occupied.Period == gap.Period && DateOnly.FromDateTime(occupied.Start) == date
            : row.Item is { } item && item.Date == date
                && (item.HasExactTime ? DayAgenda.PeriodAt(item.StartsAt.Hour) : item.EffectivePeriodKey) == gap.Period);
    }

    public Task OpenNearbyAssistantAsync(DayGap? gap)
    {
        if (!CanUseSelectedDay || !ShowAssistant || _overviewSchedule is not { } schedule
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

    internal IReadOnlyList<DayMapMarker> MapFallback()
    {
        if (!CanUseSelectedDay || SelectedDayFilter is not { } day) return [];
        var grants = CatalogAccess.Active(_sessionService, _bootstrapStore.CurrentEntitlements, DateTimeOffset.UtcNow);
        return DayMapFrame.Fallback(_selectedHotelBase, day.City,
            _recommendations.Where(place => CatalogAccess.Allows(grants, place)));
    }

    private string? ResolveGooglePlaceId(Guid id)
    {
        var place = _recommendations.FirstOrDefault(candidate => candidate.Id == id);
        var grants = CatalogAccess.Active(_sessionService, _bootstrapStore.CurrentEntitlements, DateTimeOffset.UtcNow);
        return place is not null && CatalogAccess.Allows(grants, place) ? place.ProviderPlaceId : null;
    }

    [RelayCommand]
    private Task OpenStayMapAsync(CancellationToken ct)
    {
        if (!CanOpenStayMap || _selectedHotelBase is not { } hotel) return Task.CompletedTask;
        return OpenDirectionsAsync(() => RouteDirectionsUri.ForHotel(hotel, null, ResolveGooglePlaceId),
            () => hotel == _selectedHotelBase, ct);
    }

    [RelayCommand]
    private Task DirectionsAsync(ScheduleItemDto? item, CancellationToken ct)
    {
        if (item is null || !CanUseSelectedDay || !IsVisibleStop(item)
            || !DayStops.Any(s => ReferenceEquals(s.Item, item) && s.HasDestination)) return Task.CompletedTask;
        ActiveStopId = item.Id;
        return OpenDirectionsAsync(() => RouteDirectionsUri.ForStop(item, null, ResolveGooglePlaceId),
            () => ActiveStopId == item.Id && IsVisibleStop(item), ct);
    }

    private async Task OpenDirectionsAsync(Func<Uri> destination, Func<bool> sameDestination,
        CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        var request = ++_directionsRequest;
        var version = _sessionService.ContextVersion;
        var date = _selectedDate;
        var schedule = _overviewSchedule;
        bool Current() => !ct.IsCancellationRequested && request == _directionsRequest
            && version == _sessionService.ContextVersion && date == _selectedDate
            && ReferenceEquals(schedule, _overviewSchedule) && CanUseSelectedDay && sameDestination();
        if (!Current()) return;
        ErrorMessage = null;
        // Maps resolves the current origin. A fresh GPS fix here could delay handoff for seconds.
        // Explicit origins chosen in the route planner remain independent.
        var handedOff = false;
        try
        {
            var uri = destination();
            if (!Current()) return;
            handedOff = await GoogleMapsLauncher.OpenDirectionsAsync(uri);
        }
        catch (Exception) { /* Handle unsupported devices the same as a declined launch. */ }
        // This measures only the OS handoff. Rendering the route happens outside YUKU.
        ClientDiagnostics.Record("directions_handoff_measured", new DiagnosticDetails
        {
            ElapsedMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds, Status = handedOff ? 1 : 0
        });
        if (!handedOff && Current()) ErrorMessage = LocalizationResourceManager.Instance["RevAgendaNoMap"];
    }
}
