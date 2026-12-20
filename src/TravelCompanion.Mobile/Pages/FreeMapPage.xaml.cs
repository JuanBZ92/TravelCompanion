using TravelCompanion.Mobile.Controls;
using System.ComponentModel;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

#if !WINDOWS
using MauiMap = TravelCompanion.Mobile.Controls.BatchedMap;
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Maps;
#endif

namespace TravelCompanion.Mobile.Pages;

public partial class FreeMapPage : ContentPage
{
    private readonly FreeMapViewModel _viewModel;
    private bool _isActive;
    private long _appearance;
    private string? _previewSelectionKey;

#if !WINDOWS
    private readonly MauiMap _map;
#if ANDROID
    private readonly Platforms.Android.MapZoomControls _zoomControls;
#endif
    private FreeMapPreviewDto? _renderedPreview;
    private string? _focusedMarkerKey;
    private MapSpan? _retainedRegion;
    private readonly Dictionary<Pin, EventHandler<PinClickedEventArgs>> _pinHandlers =
        new(ReferenceEqualityComparer.Instance);
#endif

    public FreeMapPage()
        : this(MauiProgram.Services.GetRequiredService<FreeMapViewModel>())
    {
    }

    public FreeMapPage(FreeMapViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;

#if !WINDOWS
        _map = new MauiMap
        {
            MapType = MapType.Street,
            IsShowingUser = false
        };
#if IOS || MACCATALYST
        Platforms.Apple.FreeMapPinIcons.Configure(_map);
#endif
        MapContainer.Children.Insert(0, _map);
#if ANDROID
        MapContainer.SetBinding(IsVisibleProperty, nameof(FreeMapViewModel.HasPreview));
        MapHeader.SizeChanged += OnInitialMapLayout;
        RootLayout.SizeChanged += OnInitialMapLayout;
        _zoomControls = new Platforms.Android.MapZoomControls(_map);
        _zoomControls.CameraReady += OnInitialMapLayout;
        MapContainer.Children.Add(_zoomControls);
#endif
        MapFallback.IsVisible = false;
        _map.HandlerChanging += (_, _) => _retainedRegion = _map.VisibleRegion ?? _retainedRegion;
        _map.HandlerChanged += (_, _) =>
        {
            var handler = _map.Handler;
            if (_retainedRegion is { } region) Dispatcher.Dispatch(() =>
            {
                if (!_isActive || handler is null || !ReferenceEquals(handler, _map.Handler)) return;
                try { _map.MoveToRegion(region); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            });
        };
#endif
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isActive = true;
        var appearance = ++_appearance;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        try
        {
            var load = _viewModel.LoadCommand.ExecuteAsync(null);
            TryUpdateMap();
            await load;
            if (_isActive && appearance == _appearance) TryUpdateMap();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            if (_isActive && appearance == _appearance) _viewModel.ErrorMessage = LocalizationResourceManager.Instance["MapLoadError"];
        }
    }

    protected override void OnDisappearing()
    {
        _isActive = false;
        _appearance++;
        _viewModel.CancelLoading();
        _viewModel.CancelCityLoad();
        base.OnDisappearing();
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FreeMapViewModel.Preview) or nameof(FreeMapViewModel.SelectedMarker))
        {
            TryUpdateMap();
            var key = _viewModel.SelectedMarker?.MarkerKey;
            if (_previewSelectionKey != key)
            {
                _previewSelectionKey = key;
                _ = ResetPreviewScrollAsync();
            }
        }
    }

    private async Task ResetPreviewScrollAsync()
    {
        try { await RecommendationPreviewScroll.ScrollToAsync(0, 0, false); }
        catch (Exception exception) { System.Diagnostics.Debug.WriteLine(exception); }
    }

    private void TryUpdateMap()
    {
        if (!_isActive) return;
        if (Dispatcher.IsDispatchRequired) { Dispatcher.Dispatch(TryUpdateMap); return; }
        try
        {
            UpdateMapViewport();
#if ANDROID
            // Leave both the preview and the selected key pending until the native camera can move.
            if (_viewModel.HasPreview && !Platforms.Android.FreeMapViewport.CanRender(
                _zoomControls.IsCameraReady, RootLayout.Width, RootLayout.Height, MapHeader.Height, _viewModel.HasSelection))
                return;
#endif
            RefreshMap();
            FocusSelectedMarker();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
#if !WINDOWS
            _renderedPreview = null;
#endif
            _viewModel.ErrorMessage = LocalizationResourceManager.Instance["MapLoadError"];
        }
    }

#if ANDROID
    private void OnInitialMapLayout(object? sender, EventArgs e)
    {
        if (_viewModel.HasPreview && (!ReferenceEquals(_renderedPreview, _viewModel.Preview)
            || _focusedMarkerKey != _viewModel.SelectedMarker?.MarkerKey)) TryUpdateMap();
    }
#endif

    private void RefreshMap()
    {
#if !WINDOWS
        using var update = _map.BeginUpdate();
        var preview = _viewModel.Preview;
        if (ReferenceEquals(preview, _renderedPreview)) return;
        var changedCity = preview?.City.Slug != _renderedPreview?.City.Slug;
        _renderedPreview = preview;
        if (preview is null)
        {
            _focusedMarkerKey = null;
            _retainedRegion = null;
            ClearPins();
            _map.MapElements.Clear();
            return;
        }

        // Native marker icons are created when the pin is added. Recreate a pin if its access changes.
        var keys = preview.Markers.Select(marker => (marker.MarkerKey, marker.Access)).ToHashSet();
        foreach (var pin in _pinHandlers.Keys.ToArray())
        {
            if (pin.BindingContext is FreeMapMarkerDto old && keys.Contains((old.MarkerKey, old.Access))) continue;
            pin.MarkerClicked -= _pinHandlers[pin];
            _pinHandlers.Remove(pin);
            _map.Pins.Remove(pin);
        }
        _map.MapElements.Clear();

        var pinsByKey = _pinHandlers.Keys.OfType<RecommendationMapPin>()
            .ToDictionary(pin => ((FreeMapMarkerDto)pin.BindingContext).MarkerKey, StringComparer.Ordinal);
        foreach (var marker in preview.Markers)
        {
            var isUnlocked = marker.Access == FreeMapMarkerAccess.Unlocked;
            pinsByKey.TryGetValue(marker.MarkerKey, out var pin);
            if (pin is null)
            {
                pin = new RecommendationMapPin { IsSelected = marker.MarkerKey == _viewModel.SelectedMarker?.MarkerKey };
                var capturedPin = pin;
                EventHandler<PinClickedEventArgs> handler = (_, args) =>
                {
                    args.HideInfoWindow = true;
                    if (_isActive && capturedPin.BindingContext is FreeMapMarkerDto current) _viewModel.SelectMarker(current);
                };
                pin.MarkerClicked += handler;
                _pinHandlers[pin] = handler;
            }
            pin.Label = isUnlocked ? marker.Recommendation?.Title ?? "YUKU" : LocalizationResourceManager.Instance["MapLockedPinTitle"];
            pin.Address = isUnlocked ? marker.Recommendation?.Neighborhood ?? string.Empty : string.Empty;
            pin.BindingContext = marker;
            pin.Type = isUnlocked ? PinType.Place : PinType.Generic;
            if (pin.Location is null || pin.Location.Latitude != (double)marker.Latitude || pin.Location.Longitude != (double)marker.Longitude)
                pin.Location = new Location((double)marker.Latitude, (double)marker.Longitude);
            if (!_map.Pins.Contains(pin)) _map.Pins.Add(pin);
        }

        if (!changedCity) return;
        var center = new Location((double)preview.City.CenterLatitude, (double)preview.City.CenterLongitude);
        var radiusKm = 4.5;
        foreach (var marker in preview.Markers)
            radiusKm = Math.Max(radiusKm, Location.CalculateDistance(center,
                new Location((double)marker.Latitude, (double)marker.Longitude), DistanceUnits.Kilometers) * 1.15);
#if ANDROID
        if (!_viewModel.HasSelection && preview.Markers.Count > 0)
        {
            var north = (double)preview.Markers.Max(marker => marker.Latitude);
            if (north > center.Latitude)
            {
                var northKm = Location.CalculateDistance(center, new Location(north, center.Longitude), DistanceUnits.Kilometers);
                radiusKm = Platforms.Android.FreeMapViewport.FitHeader(radiusKm, northKm,
                    RootLayout.Width, RootLayout.Height, MapHeader.Y + MapHeader.Height);
            }
        }
#endif
        _map.MoveToRegion(MapSpan.FromCenterAndRadius(center, Distance.FromKilometers(radiusKm)));
#endif
    }

    private void FocusSelectedMarker()
    {
#if !WINDOWS
        using var update = _map.BeginUpdate();
        foreach (var pin in _map.Pins.OfType<RecommendationMapPin>().ToList())
        {
            var selected = pin.BindingContext is FreeMapMarkerDto current
                && current.MarkerKey == _viewModel.SelectedMarker?.MarkerKey;
            if (pin.IsSelected == selected) continue;
            pin.IsSelected = selected;
            pin.Handler?.UpdateValue(nameof(RecommendationMapPin.IsSelected));
            _map.Pins.Remove(pin);
            _map.Pins.Add(pin);
        }

        var marker = _viewModel.SelectedMarker;
        if (_focusedMarkerKey == marker?.MarkerKey) return;
        _focusedMarkerKey = marker?.MarkerKey;
        if (marker is null)
        {
            return;
        }

        var location = new Location((double)marker.Latitude, (double)marker.Longitude);
        _map.MoveToRegion(MapSpan.FromCenterAndRadius(location, Distance.FromKilometers(1.2)));
#endif
    }

#if !WINDOWS
    private void ClearPins()
    {
        foreach (var (pin, handler) in _pinHandlers)
        {
            pin.MarkerClicked -= handler;
        }

        _pinHandlers.Clear();
        _map.Pins.Clear();
    }
#endif

    protected override bool OnBackButtonPressed()
    {
        if (_viewModel.HasSelection)
        {
            _viewModel.CloseSelectionCommand.Execute(null);
            return true;
        }
        return base.OnBackButtonPressed();
    }

    private void OnPageLayoutSizeChanged(object? sender, EventArgs e) =>
        RecommendationPreviewScroll.MaximumHeightRequest = Math.Clamp(RootLayout.Height * 0.36, 100, 280);

    private void OnPreviewSizeChanged(object? sender, EventArgs e) => UpdateMapViewport();

    private void UpdateMapViewport()
    {
        // Center the selected marker in the visible area above the scrollable card.
        var inset = _viewModel?.HasPreview == true && PreviewPanel.Height > 0
            ? PreviewPanel.Height + PreviewPanel.Margin.Bottom + 18 : 0;
        var selected = _viewModel?.HasSelection == true;
        MapContainer.Margin = new Thickness(0, 0, 0, selected ? inset : 0);
#if ANDROID
        // The summary overlays the full map. Only lift the buttons, keeping the camera in place.
        _zoomControls.Margin = new Thickness(8, 8, 8, selected ? 8 : inset + 8);
#endif
    }
}
