using System.ComponentModel;
using TravelCompanion.Mobile.Controls;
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
    private bool _stacked;

#if !WINDOWS
    private readonly MauiMap _map;
#if ANDROID
    private readonly Platforms.Android.MapZoomControls _zoomControls;
#endif
    private string? _renderedCity;
    private long _renderedEpoch;
    private string? _focusedMarkerKey;
    private MapSpan? _retainedRegion;
    private MapSpan? _summaryRegion;
    private bool _pendingLayout;
    private bool _pendingClusters;
    private readonly Dictionary<string, (RecommendationMapPin Pin, FreeMapCluster Cluster)> _pins = [];
#endif

    public FreeMapPage() : this(MauiProgram.Services.GetRequiredService<FreeMapViewModel>()) { }

    public FreeMapPage(FreeMapViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        PinSheet.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsVisible)) UpdateOverlay();
        };
#if !WINDOWS
        _map = new MauiMap { MapType = MapType.Street, IsShowingUser = false };
        _map.MapClicked += (_, _) =>
        {
            if (_isActive && _viewModel.HasSelection) _viewModel.CloseSelectionCommand.Execute(null);
        };
#if IOS || MACCATALYST
        Platforms.Apple.FreeMapPinIcons.Configure(_map);
#endif
        MapContainer.Children.Insert(0, _map);
#if ANDROID
        _zoomControls = new Platforms.Android.MapZoomControls(_map);
        _zoomControls.CameraReady += OnInitialMapLayout;
        MapContainer.Children.Add(_zoomControls);
#endif
        MapFallback.IsVisible = false;
        _map.SizeChanged += OnInitialMapLayout;
        _map.HandlerChanging += (_, _) => _retainedRegion = _map.VisibleRegion ?? _retainedRegion;
        _map.HandlerChanged += OnInitialMapLayout;
#endif
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isActive = true;
        var appearance = ++_appearance;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
#if !WINDOWS
        _map.PropertyChanged -= OnCameraChanged;
        _map.PropertyChanged += OnCameraChanged;
#endif
        try
        {
            UpdateOverlay();
            var load = _viewModel.LoadCommand.ExecuteAsync(null);
            ScheduleRender();
            await load;
            if (_isActive && appearance == _appearance) ScheduleRender();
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
        PinSheet.Close(restoreFocus: false);
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
#if !WINDOWS
        _map.PropertyChanged -= OnCameraChanged;
        // The singleton can be hidden when the next user signs in. Release native
        // handlers and their bound catalog rows now. Keep only the same-session camera.
        DrawPins([]);
#endif
        _viewModel.CancelLoading();
        _viewModel.CancelCityLoad();
        base.OnDisappearing();
    }

    protected override bool OnBackButtonPressed() =>
        PinSheet.Close() || _viewModel.TryCloseOverlay() || base.OnBackButtonPressed();

    private void OnOpenPin(object? sender, EventArgs e) => PinSheet.Open(OpenPin, MapContent);

    private void UpdateOverlay()
    {
        var picker = _viewModel.IsCityPickerOpen;
        var covered = picker || PinSheet.IsVisible;
        Shell.SetTabBarIsVisible(this, !covered);
        MapContent.IsVisible = !picker;
        MapContent.InputTransparent = covered;
        if (!picker) return;
        Dispatcher.Dispatch(async () =>
        {
            if (!_isActive || !_viewModel.IsCityPickerOpen || CityScroll.Handler is null) return;
            await CityScroll.ScrollToAsync(0, 0, false);
            if (_viewModel.IsCityPickerOpen) PickerTitle.SetSemanticFocus();
        });
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_isActive) return;
        switch (e.PropertyName)
        {
            case nameof(FreeMapViewModel.HasError) when _viewModel.HasError:
                Dispatcher.Dispatch(async () =>
                {
                    if (_isActive && _viewModel.HasError && RecommendationPreviewScroll.Handler is not null)
                        await RecommendationPreviewScroll.ScrollToAsync(0, 0, false);
                });
                break;
            case nameof(FreeMapViewModel.IsCityPickerOpen):
                UpdateOverlay();
                if (!_viewModel.IsCityPickerOpen)
                {
                    ScheduleRender();
                    RestoreFocus();
                }
                break;
            case nameof(FreeMapViewModel.SelectedMarker):
                var key = _viewModel.SelectedMarker?.MarkerKey;
                if (_previewSelectionKey != key)
                {
                    _previewSelectionKey = key;
                    UpdatePanelHeight();
                    Dispatcher.Dispatch(async () =>
                    {
                        if (!_isActive || key != _viewModel.SelectedMarker?.MarkerKey) return;
                        await RecommendationPreviewScroll.ScrollToAsync(0, 0, false);
                        if (_viewModel.HasSelection) CloseCard.SetSemanticFocus();
                        else RestoreFocus();
                    });
                }
                ScheduleRender();
                break;
            case nameof(FreeMapViewModel.Preview):
            case nameof(FreeMapViewModel.VisibleMarkers):
                ScheduleRender();
                break;
            case nameof(FreeMapViewModel.PassCountText):
                Dispatcher.Dispatch(ArrangeFilters);
                break;
        }
    }

    private void RestoreFocus() => Dispatcher.Dispatch(() =>
    {
        if (!_isActive || _viewModel.IsCityPickerOpen || PinSheet.IsVisible) return;
        var target = _viewModel.ShowCityPickerAction ? ChangeCity : _viewModel.IsFreeFilter ? FreeFilter : PassFilter;
        if (!target.IsVisible || target.Handler is null) return;
        target.Focus();
        target.SetSemanticFocus();
    });

    private void OnCityLoaded(object? sender, EventArgs e)
    {
        if (sender is not Button button) return;
        SizeCityTab(button);
        if (button.BindingContext is FreeMapCityOption { IsCurrent: true })
            Dispatcher.Dispatch(async () =>
            {
                if (_isActive && button.Handler is not null && button.Parent?.Parent == CityTabs)
                    await CityStrip.ScrollToAsync(button, ScrollToPosition.Center, false);
            });
    }

    private void SizeCityTab(Button button)
    {
        if (RootLayout.Width > 0)
            button.MinimumWidthRequest = Math.Max(86, Math.Floor((RootLayout.Width - 32) / 3));
    }

    private void OnFilterSizeChanged(object? sender, EventArgs e) => ArrangeFilters();

    private void ArrangeFilters()
    {
        if (Filters.Width <= 0 || !Filters.IsVisible || PassFilter.Handler is null || FreeFilter.Handler is null) return;
        static Size Natural(Button button) => ((IView)button).Measure(double.PositiveInfinity, double.PositiveInfinity);
        var free = Natural(FreeFilter);
        var pass = Natural(PassFilter);
        var stack = ExploreTitle.Height > 46
            || Math.Max(free.Width, pass.Width) * 2 + Filters.ColumnSpacing > Filters.Width
            || Math.Max(free.Height, pass.Height) > 54;
#if ANDROID
        stack |= HasLargeText();
#endif
        if (stack == _stacked) return;
        _stacked = stack;
        Grid.SetRow(PassSlot, stack ? 1 : 0);
        Grid.SetColumn(PassSlot, stack ? 0 : 1);
        Grid.SetColumnSpan(FreeSlot, stack ? 2 : 1);
        Grid.SetColumnSpan(PassSlot, stack ? 2 : 1);
        Filters.RowSpacing = stack ? 6 : 0;
    }

    private void OnPageLayoutSizeChanged(object? sender, EventArgs e)
    {
        if (RootLayout.Width > 0) OpenPin.MaximumWidthRequest = Math.Max(96, (RootLayout.Width - 48) / 2);
        foreach (var button in CityTabs.Children.OfType<Grid>().SelectMany(row => row.Children).OfType<Button>())
            SizeCityTab(button);
        UpdatePanelHeight();
        ScheduleRender();
    }

    private void OnHeaderSizeChanged(object? sender, EventArgs e)
    {
        UpdatePanelHeight();
        ArrangeFilters();
        ScheduleRender();
    }

    private void UpdatePanelHeight()
    {
        if (RootLayout.Height <= 0) return;
        // Keep the action strip fixed and reserve room for native zoom controls and credits.
        var available = RootLayout.Height - Math.Max(0, MapHeader.Height);
        var actions = _viewModel?.HasSelection == true ? 105 : 0;
        RecommendationPreviewScroll.MaximumHeightRequest = Math.Max(68, Math.Min(available * .57, available - 148 - actions));
    }

    private void OnPreviewSizeChanged(object? sender, EventArgs e) => ScheduleRender();
    private void OnInitialMapLayout(object? sender, EventArgs e) => ScheduleRender();

    private void ScheduleRender()
    {
#if !WINDOWS
        if (!_isActive || _pendingLayout) return;
        _pendingLayout = true;
        Dispatcher.Dispatch(() =>
        {
            _pendingLayout = false;
            if (!_isActive) return;
            try { RenderMap(); }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                _renderedCity = null;
                _viewModel.ErrorMessage = LocalizationResourceManager.Instance["MapLoadError"];
            }
        });
#endif
    }

#if !WINDOWS
    private void OnCameraChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(_map.VisibleRegion) || _pendingClusters || !_viewModel.HasVisiblePassMarkers) return;
        _pendingClusters = true;
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(120), () =>
        {
            _pendingClusters = false;
            if (_isActive && _viewModel.HasVisiblePassMarkers) ScheduleRender();
        });
    }

    private void RenderMap()
    {
        if (_renderedEpoch != _viewModel.CatalogEpoch || _viewModel.Preview is null)
        {
            _renderedEpoch = _viewModel.CatalogEpoch;
            _renderedCity = _focusedMarkerKey = null;
            _previewSelectionKey = null;
            _retainedRegion = _summaryRegion = null;
            DrawPins([]);
        }
        if (_viewModel.Preview is not { } preview) return;

        // The native map occupies only the row between the measured header and footer.
        // Wait for the map itself, not just its parent, before consuming a pending camera move.
        if (_viewModel.IsCityPickerOpen || _map.Handler is null || _map.Width <= 0 || _map.Height <= 0 || MapHeader.Height <= 0) return;
#if ANDROID
        if (!Platforms.Android.FreeMapViewport.CanRender(_zoomControls.IsCameraReady,
                _map.Width, _map.Height, MapHeader.Height, _viewModel.HasSelection)) return;
#endif
        var cityChanged = _renderedCity != preview.City.Slug;
        var marker = _viewModel.SelectedMarker;
        var target = _retainedRegion;
        if (cityChanged)
        {
            target = CityRegion(preview);
            _summaryRegion = null;
            _focusedMarkerKey = null;
        }
        if (_focusedMarkerKey != marker?.MarkerKey)
        {
            if (marker is not null)
            {
                _summaryRegion ??= target ?? _map.VisibleRegion;
                target = MapSpan.FromCenterAndRadius(LocationOf(marker), Distance.FromKilometers(1.2));
            }
            else
            {
                target = _summaryRegion;
                _summaryRegion = null;
            }
        }
        var span = target ?? _map.VisibleRegion;
        DrawPins(FreeMapClusters.Group(_viewModel.VisibleMarkers, marker?.MarkerKey, span?.LatitudeDegrees ?? 0,
            span?.LongitudeDegrees ?? 0, _map.Width, _map.Height));
        if (target is not null) _map.MoveToRegion(target);
        _retainedRegion = null;
        _focusedMarkerKey = marker?.MarkerKey;
        _renderedCity = preview.City.Slug;
    }

    private MapSpan CityRegion(FreeMapPreviewDto preview)
    {
        var center = new Location((double)preview.City.CenterLatitude, (double)preview.City.CenterLongitude);
        var radiusKm = 4.5;
        foreach (var marker in preview.Markers)
            radiusKm = Math.Max(radiusKm, Location.CalculateDistance(center, LocationOf(marker), DistanceUnits.Kilometers) * 1.15);
#if ANDROID
        if (preview.Markers.Count > 0)
        {
            var north = (double)preview.Markers.Max(marker => marker.Latitude);
            if (north > center.Latitude)
            {
                var northKm = Location.CalculateDistance(center, new Location(north, center.Longitude), DistanceUnits.Kilometers);
                radiusKm = Platforms.Android.FreeMapViewport.FitHeader(radiusKm, northKm, _map.Width, _map.Height, 0);
            }
        }
#endif
        return MapSpan.FromCenterAndRadius(center, Distance.FromKilometers(radiusKm));
    }

    private void DrawPins(IReadOnlyList<FreeMapCluster> groups)
    {
        using var update = _map.BeginUpdate();
        var live = groups.Select(group => group.Marker.MarkerKey).ToHashSet(StringComparer.Ordinal);
        foreach (var key in _pins.Keys.Where(key => !live.Contains(key)).ToArray()) RemovePin(key);

        foreach (var group in groups)
        {
            var marker = group.Marker;
            var key = marker.MarkerKey;
            var selected = key == _viewModel.SelectedMarker?.MarkerKey;
            if (_pins.TryGetValue(key, out var old))
            {
                if (old.Cluster == group && old.Pin.IsSelected == selected) continue;
                // Both native platforms read the icon and z priority when inserting the pin.
                RemovePin(key);
            }
            var place = marker.Access == FreeMapMarkerAccess.Unlocked ? marker.Recommendation : null;
            var resources = LocalizationResourceManager.Instance;
            var pin = new RecommendationMapPin
            {
                BindingContext = marker,
                Location = LocationOf(marker),
                IsSelected = selected,
                ClusterCount = group.Count,
                BadgeBelowAnchor = group.BadgeBelowAnchor,
                Label = group.Count > 1 ? string.Format(resources["KyotoCluster"], group.Count)
                    : place?.Title ?? resources["MapLockedPinTitle"],
                Address = place?.Neighborhood ?? string.Empty,
                Type = place is null ? PinType.Generic : PinType.Place
            };
            pin.MarkerClicked += OnMarkerClicked;
            _pins.Add(key, (pin, group));
            _map.Pins.Add(pin);
        }
    }

    private void RemovePin(string key)
    {
        var pin = _pins[key].Pin;
        pin.MarkerClicked -= OnMarkerClicked;
        _pins.Remove(key);
        _map.Pins.Remove(pin);
    }

    private void OnMarkerClicked(object? sender, PinClickedEventArgs args)
    {
        args.HideInfoWindow = true;
        if (!_isActive || PinSheet.IsVisible || _viewModel.IsCityPickerOpen
            || sender is not RecommendationMapPin { BindingContext: FreeMapMarkerDto marker } pin
            || !_pins.TryGetValue(marker.MarkerKey, out var current) || !ReferenceEquals(current.Pin, pin)
            || !_viewModel.VisibleMarkers.Contains(marker)) return;

        if (current.Cluster.CanZoom && _map.VisibleRegion is { LatitudeDegrees: > .001 } region)
        {
            _map.MoveToRegion(new MapSpan(LocationOf(marker), region.LatitudeDegrees / 3, region.LongitudeDegrees / 3));
            return;
        }
        // Identical coordinates cannot be separated by zoom. Use the same filtered arrows.
        _viewModel.SelectMarker(marker);
    }

    private static Location LocationOf(FreeMapMarkerDto marker) => new((double)marker.Latitude, (double)marker.Longitude);
#endif
}
