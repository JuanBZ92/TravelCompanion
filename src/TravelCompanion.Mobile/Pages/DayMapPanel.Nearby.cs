#if !WINDOWS
using Microsoft.Maui.Controls.Maps;
using TravelCompanion.Mobile.Controls;
#endif
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Pages;

public sealed partial class DayMapPanel
{
    // Keep Google route geometry off MapKit while compatibility is unverified.
#if ANDROID
    private const bool CompatibleMap = true;
#else
    private const bool CompatibleMap = false;
#endif
    private readonly DayRouteService _routes = new(MauiProgram.Services.GetRequiredService<AuthSessionService>(),
        MauiProgram.Services.GetRequiredService<TravelCompanionApiClient>(),
        MauiProgram.Services.GetRequiredService<MobileBootstrapStore>(), CompatibleMap);
    private TaskCompletionSource<bool> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IDispatcherTimer? _accessTimer;
    private bool _active;
    private bool _sheetOpen;
    private DayGap? _gap;
    private Window? _activeWindow;
    private DayNearbyResult? _shown;
    private IReadOnlyList<DayMapMarker>? _routeBounds;
    public event EventHandler? NearbyInvalidated;
    internal event Action<DayNearbyResult, DayNearbyPlace[], int>? SuggestionsOverlapped;
    public string Mode { get; private set; } = "WALK";
    internal bool CanRoute => CompatibleMap && _active && IsCurrent && _sessions.CanCalculateRoutes
        && Connectivity.Current.NetworkAccess == NetworkAccess.Internet && CurrentLeg()?.Leg.CanDraw == true;

    private IReadOnlyList<DayMapMarker>? _suggestionBounds;
    internal void UpdateSuggestions(IReadOnlyList<DayNearbyPlace> entries)
    {
#if !WINDOWS
        try
        {
            _suggestionBounds = null;
            using (_map.BeginUpdate())
            {
                foreach (var old in _map.Pins.OfType<NearbyMapPin>().ToArray())
                {
                    old.MarkerClicked -= OnSuggestionTapped;
                    _map.Pins.Remove(old);
                }
                if (_shown is { } result && IsNearbyCurrent(result) && entries.Count > 0)
                {
                    var bounds = (_routeBounds ?? _markers.Where(m => m.Contains(result.Origin?.Item.Id)).ToArray()).ToList();
                    var allowed = ReferenceEquals(entries, result.Places)
                        ? null : result.Places.ToHashSet(ReferenceEqualityComparer.Instance);
                    foreach (var entry in entries)
                    {
                        if (allowed != null && !allowed.Contains(entry)
                            || !RouteDirectionsUri.HasCoordinates(entry.Place.Latitude, entry.Place.Longitude)) continue;
                        var pin = new NearbyMapPin(entry);
                        pin.MarkerClicked += OnSuggestionTapped;
                        _map.Pins.Add(pin);
                        bounds.Add(new(entry.Place.Latitude, entry.Place.Longitude, []));
                    }
                    if (bounds.Count > 0) _suggestionBounds = bounds;
                }
            }
            UpdateMapVisibility();
            QueueFrame();
        }
        catch (Exception ex) { MapFailed(ex); }
#endif
    }

#if !WINDOWS
    private async void OnSuggestionTapped(object? sender, PinClickedEventArgs e)
    {
        e.HideInfoWindow = true;
        if (_choosing || sender is not NearbyMapPin pin || !_map.Pins.Contains(pin)
            || _shown is not { } shown || !IsNearbyCurrent(shown)) return;
        _choosing = true;
        try
        {
            var camera = CurrentCamera();
            var place = pin.Entry.Place;
            var rows = _map.Pins.OfType<NearbyMapPin>().Select(p => p.Entry)
                .Where(entry => camera.Overlaps(place.Latitude, place.Longitude, entry.Place.Latitude, entry.Place.Longitude))
                .ToArray();
            var separate = rows.Any(row => row.Place.Latitude != place.Latitude || row.Place.Longitude != place.Longitude);
            if (ZoomToSeparate(camera, place.Latitude, place.Longitude, separate)) return;
            if (rows.Length > 1)
            {
                SuggestionsOverlapped?.Invoke(shown, rows, Array.IndexOf(rows, pin.Entry));
                return;
            }
            await OpenSuggestionAsync(shown, pin.Entry);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ClientDiagnostics.Record("nearby_detail_failed", exception: ex); }
        finally { _choosing = false; }
    }
#endif

    internal Task OpenSuggestionAsync(DayNearbyResult result, DayNearbyPlace entry)
    {
        if (!IsNearbyCurrent(result) || !result.Places.Contains(entry)) return Task.CompletedTask;
        SaveReturnFrame();
        var args = new ShellNavigationQueryParameters
        {
            ["Recommendation"] = entry.Place, ["IsUnlocked"] = true, ["VisitDate"] = result.Date
        };
        if (result.Gap is not null) args["VisitGap"] = result.Gap;
        return Shell.Current.GoToAsync(nameof(RecommendationDetailPage), args);
    }

    public void SetMode(string mode)
    {
        if (mode == Mode || mode is not ("WALK" or "TRANSIT" or "DRIVE")) return;
        Mode = mode;
        SyncRoute(notify: false);
    }

    public void SetSheetOpen(bool open)
    {
        if (open == _sheetOpen) return;
        CloseOverlap();
        _sheetOpen = open;
        _surface.IsVisible = !open;
        _cards.IsVisible = !open && _stops.Count != 0;
        if (!open)
        {
            _shown = null;
            UpdateSuggestions([]);
            _gap = null;
            _alignCard = _selected.HasValue;
            SyncRoute(notify: false);
        }
        LayoutCards();
        UpdateNotice();
    }

    private void ActivateRoutes()
    {
        if (!_active)
        {
            _active = true;
            if (_ready.Task.IsCompletedSuccessfully && !_ready.Task.Result)
                _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
            // MAUI can expose IsLoaded before the Loaded callback has connected the view model.
            if (IsLoaded && _model != null) _ready.TrySetResult(true);
            _accessTimer = Dispatcher.CreateTimer();
            _accessTimer.Interval = TimeSpan.FromSeconds(1);
            _accessTimer.Tick += OnAccessTick;
            _accessTimer.Start();
            ObserveWindow();
        }
        SyncRoute();
    }

    private void ObserveWindow()
    {
        if (ReferenceEquals(_activeWindow, Window)) return;
        if (_activeWindow is not null) _activeWindow.Resumed -= OnResumed;
        _activeWindow = Window;
        if (_activeWindow is not null) _activeWindow.Resumed += OnResumed;
    }

    private void OnResumed(object? sender, EventArgs e) => Dispatcher.Dispatch(() =>
    {
        if (!_active || !IsLoaded || sender != _activeWindow) return;
        Refresh();
        CheckRoute();
    });

    public void Deactivate()
    {
        _active = false;
        CloseOverlap();
#if !WINDOWS
        _markerZoom.Reset();
#endif
        _ready.TrySetResult(false);
        if (_accessTimer is not null)
        {
            _accessTimer.Stop();
            _accessTimer.Tick -= OnAccessTick;
            _accessTimer = null;
        }
        if (_activeWindow is not null) _activeWindow.Resumed -= OnResumed;
        _activeWindow = null;
        _gap = null;
        _shown = null;
        _routes.Clear();
        RemoveRoute();
        SetSheetOpen(false);
    }

    private void OnAccessTick(object? sender, EventArgs e) => CheckRoute();

    private void CheckRoute()
    {
        if (!_active || !IsLoaded) return;
        if (!IsCurrent && (_stops.Count > 0 || _fallback.Count > 0 || _shown != null)) Refresh();
        else SyncRoute();
        if (_shown is not null && !IsNearbyCurrent(_shown))
        {
            _shown = null;
            NearbyInvalidated?.Invoke(this, EventArgs.Empty);
        }
    }

    private (TripScheduleDto Schedule, DateOnly Date, DayLeg Leg, string City)? CurrentLeg()
    {
        if (!_active || !IsCurrent || _model?.NearbySchedule is not { } schedule
            || _model.SelectedDayFilter is not { IsLocked: false } day
            || _stops.Count > 0 && !ReferenceEquals(_stops, _model.DayStops)) return null;
        if (_gap is not null && !ScheduleViewModel.ContainsPeriod(_model.Agenda, _gap)) _gap = null;
        // Adding to a period searches the entire catalog. Only explicitly nearby exploration needs a route.
        var leg = _gap is null ? DayLeg.Select(_stops, _selected, null, schedule.TimeZoneId) : default;
        return (schedule, day.Date, leg, day.City);
    }

    private void SyncRoute(bool notify = true, bool retry = false)
    {
        var selection = CurrentLeg();
        var changed = selection is { } active
            ? _routes.Select(active.Schedule, active.Date, active.Leg, Mode,
                Connectivity.Current.NetworkAccess == NetworkAccess.Internet, retry, active.City)
            : _routes.Clear();
        if (!changed) return;
        _shown = null;
        RemoveRoute();
        UpdateNotice();
        if (selection is { } current) _ = RenderRouteAsync(current.Leg, _routes.Geometry);
        if (notify && _sheetOpen && _ready.Task.IsCompletedSuccessfully)
            NearbyInvalidated?.Invoke(this, EventArgs.Empty);
    }

    internal bool IsNearbyCurrent(DayNearbyResult result) =>
        _active && IsCurrent && _routes.IsCurrent(result)
        && result.Offline == (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
        && CurrentLeg() is { } current && current.Date == result.Date && result.Gap == _gap
        && (result.City is null || result.City == current.City.Trim())
        && current.Leg.Origin?.Item == result.Origin?.Item && current.Leg.Destination?.Item == result.Destination?.Item;

    internal Task<bool> WaitForDayAsync() => _ready.Task;

    internal async Task<DayNearbyResult?> LoadNearbyAsync(DayGap? gap = null, CancellationToken ct = default, bool retry = false)
    {
        if (!_active) return null;
        try { if (!await _ready.Task.WaitAsync(ct)) return null; }
        catch (OperationCanceledException) { return null; }
        if (gap is not null)
        {
            if (_model is null || !ScheduleViewModel.ContainsPeriod(_model.Agenda, gap)) return null;
            _gap = gap;
        }
        else _gap = null;
        SyncRoute(notify: false, retry: retry);
        if (CurrentLeg() is not { } current) return null;
        var result = await _routes.LoadNearbyAsync(current.Schedule, current.Leg, gap, retry, ct);
        if (ct.IsCancellationRequested || result is null || !IsNearbyCurrent(result)) return null;
        _shown = result;
        return result;
    }

    private void RemoveRoute()
    {
        if (_routeBounds is null) return;
        _routeBounds = null;
#if !WINDOWS
        UpdateMapVisibility();
#endif
#if ANDROID
        try
        {
            using (_map.BeginUpdate()) _map.MapElements.Clear();
        }
        catch (Exception ex) { MapFailed(ex); }
#endif
        QueueFrame();
    }

    private async Task RenderRouteAsync(DayLeg leg, Task<IReadOnlyList<ItineraryRoutePointDto>?> request)
    {
        var path = await request;
        if (path is null || !ReferenceEquals(_routes.Geometry, request) || !_active || !IsCurrent
            || !_sessions.CanCalculateRoutes || Connectivity.Current.NetworkAccess != NetworkAccess.Internet) return;
#if ANDROID
        try
        {
            var line = new Microsoft.Maui.Controls.Maps.Polyline { StrokeWidth = 5 };
            line.SetAppTheme(Microsoft.Maui.Controls.Maps.MapElement.StrokeColorProperty,
                RevampPalette.Get("RevAccent", AppTheme.Light), RevampPalette.Get("RevAccent", AppTheme.Dark));
            foreach (var point in path) line.Geopath.Add(new Location(point.Latitude, point.Longitude));
            _routeBounds = leg.Bounds(path);
            using (_map.BeginUpdate()) _map.MapElements.Add(line);
            UpdateNotice();
            QueueFrame();
        }
        catch (Exception ex)
        {
            RemoveRoute();
            MapFailed(ex);
        }
#endif
    }
}
