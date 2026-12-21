using System;
using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Maui;
using TravelCompanion.Mobile.Controls;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

#if IOS || MACCATALYST
using MapKit;
using UIKit;
#endif
#if !WINDOWS
using MauiMap = TravelCompanion.Mobile.Controls.BatchedMap;
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Maps;
#endif

namespace TravelCompanion.Mobile.Pages;

public partial class MapPage : ContentPage
{
    private readonly MapViewModel _viewModel;
    private CatalogAccessWatch? _accessWatch;
    private readonly ILogger<MapPage> _logger;
    private CancellationTokenSource? _searchDebounce;
    private string? _previewSelectionKey;

#if !WINDOWS
    private readonly MauiMap _map;
    private readonly Dictionary<Pin, EventHandler<PinClickedEventArgs>> _pinHandlers =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, RecommendationMapPin> _pinsBySelectionKey = new(StringComparer.Ordinal);
    private bool _isSubscribedToRecommendations;
    private bool _hasRenderedPins;
    private string? _focusedSelectionKey;
    private MapSpan? _retainedRegion;
#endif

    public MapPage()
        : this(
            MauiProgram.Services.GetRequiredService<MapViewModel>(),
            MauiProgram.Services.GetRequiredService<ILogger<MapPage>>())
    {
    }

    public MapPage(
        MapViewModel viewModel,
        ILogger<MapPage> logger)
    {
        var stopwatch = Stopwatch.StartNew();
        InitializeComponent();
        stopwatch.Stop();
        BindingContext = viewModel;
        _viewModel = viewModel;
        _logger = logger;

#if !WINDOWS
        var mapStopwatch = Stopwatch.StartNew();
        _map = new MauiMap(MapSpan.FromCenterAndRadius(
            new Location(35.681236, 139.767125),
            Distance.FromKilometers(8)))
        {
            IsShowingUser = false,
            MapType = MapType.Street
        };

        MapContainer.Children.Clear();
        _map.AttachTo(MapContainer, PlaceSheet, MapHost);
        _map.MapClicked += (_, _) => DismissSearchKeyboard();
        _map.HandlerChanging += (_, _) => _retainedRegion = _map.VisibleRegion ?? _retainedRegion;
        _map.HandlerChanged += (_, _) =>
        {
            var handler = _map.Handler;
            if (_retainedRegion is { } region) Dispatcher.Dispatch(() =>
            {
                if (!_isSubscribedToRecommendations || handler is null || !ReferenceEquals(handler, _map.Handler)) return;
                try { _map.MoveToRegion(region); }
                catch (Exception ex) { _logger.LogDebug(ex, "Could not restore map region."); }
            });
        };
#if IOS || MACCATALYST
        _map.HandlerChanged += OnMapHandlerChanged;
#endif
        mapStopwatch.Stop();
        _logger.LogInformation(
            "Map native control initialized in {ElapsedMs}ms.",
            mapStopwatch.Elapsed.TotalMilliseconds);
#endif

        _logger.LogInformation(
            "Map page initialized in {ElapsedMs}ms. HasLoaded={HasLoaded}.",
            stopwatch.Elapsed.TotalMilliseconds,
            _viewModel.HasLoaded);
    }

    protected override async void OnAppearing()
    {
        var stopwatch = Stopwatch.StartNew();
        base.OnAppearing();
        (_accessWatch ??= new(this, () => _viewModel.CheckAccess(DateTimeOffset.UtcNow))).Start();

#if !WINDOWS
        SubscribeToRecommendations();
#endif

        QueryRow.IsVisible = !string.IsNullOrWhiteSpace(_viewModel.SearchText);
        var wasLoaded = _viewModel.HasLoaded;
        if (!wasLoaded)
        {
#if !WINDOWS
            _hasRenderedPins = false;
            _focusedSelectionKey = null;
            _retainedRegion = null;
#endif
        }
        if (wasLoaded)
        {
#if !WINDOWS
            TryRefreshMapPins();
#endif
        }

        try
        {
            await _viewModel.EnsureLoadedAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not load map.");
            _viewModel.ErrorMessage = LocalizationResourceManager.Instance["MapLoadError"];
        }
        finally
        {
            stopwatch.Stop();
            _logger.LogInformation(
                "Map page appeared in {ElapsedMs}ms. WarmState={WarmState}; HasLoaded={HasLoaded}.",
                stopwatch.Elapsed.TotalMilliseconds,
                wasLoaded,
                _viewModel.HasLoaded);
        }
    }

    protected override void OnDisappearing()
    {
        _accessWatch?.Stop();
#if !WINDOWS
        UnsubscribeFromRecommendations();
#endif
        CancelSearchDebounce();
        _viewModel.CancelSearch();
        _viewModel.CancelDetails();
        _viewModel.CancelLoading();
        CloseSearch();
        base.OnDisappearing();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MapViewModel.SearchText))
        {
            QueryRow.IsVisible = !RecommendationBrowser.IsVisible && !string.IsNullOrWhiteSpace(_viewModel.SearchText);
        }
        else if (e.PropertyName == nameof(MapViewModel.VisibleNearbyRecommendations))
        {
            void ApplyRecommendations()
            {
                _ = ResetResultsScrollAsync();
            }

            if (Dispatcher.IsDispatchRequired)
            {
                Dispatcher.Dispatch(ApplyRecommendations);
            }
            else
            {
                ApplyRecommendations();
            }
        }
#if !WINDOWS
        else if (e.PropertyName == nameof(MapViewModel.CityFilters))
        {
            _hasRenderedPins = false;
            _retainedRegion = null;
        }
        else if (e.PropertyName == nameof(MapViewModel.MapRecommendations))
        {
            if (Dispatcher.IsDispatchRequired)
            {
                Dispatcher.Dispatch(() => TryRefreshMapPins());
            }
            else
            {
                TryRefreshMapPins();
            }
        }
        else if (e.PropertyName == nameof(MapViewModel.SelectedRecommendation))
        {
            void ApplySelection()
            {
                if (!_isSubscribedToRecommendations) return;
                var key = _viewModel.SelectedRecommendation?.SelectionKey;
                if (key is not null) CloseSearch();
                if (_previewSelectionKey != key)
                {
                    _previewSelectionKey = key;
                    _ = ResetPreviewScrollAsync();
                }
                TryRefreshMapPins(moveToBounds: false);
                TryFocusRecommendation(_viewModel.SelectedRecommendation);
            }

            if (Dispatcher.IsDispatchRequired)
            {
                Dispatcher.Dispatch(ApplySelection);
            }
            else
            {
                ApplySelection();
            }
        }
#endif
    }

    private async Task ResetResultsScrollAsync()
    {
        try
        {
            await ResultsScroll.ScrollToAsync(0, 0, false);
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "Could not reset the map results scroll position.");
        }
    }

    private async Task ResetPreviewScrollAsync()
    {
        try { await RecommendationPreviewScroll.ScrollToAsync(0, 0, false); }
        catch (Exception exception) { _logger.LogDebug(exception, "Could not reset map preview scroll position."); }
    }

#if !WINDOWS
    private void SubscribeToRecommendations()
    {
        if (_isSubscribedToRecommendations)
        {
            return;
        }

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _isSubscribedToRecommendations = true;
    }

    private void UnsubscribeFromRecommendations()
    {
        if (!_isSubscribedToRecommendations)
        {
            return;
        }

        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _isSubscribedToRecommendations = false;
    }

    private void RefreshMapPins(bool moveToBounds = true)
    {
        using var update = _map.BeginUpdate();
        var stopwatch = Stopwatch.StartNew();
        var recommendationsByKey = _viewModel.MapRecommendations
            .GroupBy(recommendation => recommendation.SelectionKey, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        foreach (var staleKey in _pinsBySelectionKey.Keys.Except(recommendationsByKey.Keys, StringComparer.Ordinal).ToList())
        {
            var stalePin = _pinsBySelectionKey[staleKey];
            if (_pinHandlers.Remove(stalePin, out var staleHandler))
            {
                stalePin.MarkerClicked -= staleHandler;
            }
            _map.Pins.Remove(stalePin);
            _pinsBySelectionKey.Remove(staleKey);
        }

        foreach (var (selectionKey, recommendation) in recommendationsByKey)
        {
            if (!_pinsBySelectionKey.TryGetValue(selectionKey, out var pin))
            {
                pin = new RecommendationMapPin
                {
                    Label = recommendation.Title,
                    Address = recommendation.Neighborhood,
                    Type = PinType.Place,
                    Location = new Location((double)recommendation.Latitude, (double)recommendation.Longitude),
                    IsSelected = selectionKey == _viewModel.SelectedRecommendation?.SelectionKey
                };
                EventHandler<PinClickedEventArgs> handler = (_, args) =>
                {
                    args.HideInfoWindow = true;
                    void SelectPin()
                    {
                        if (!_isSubscribedToRecommendations) return;
                        var current = _viewModel.MapRecommendations
                            .FirstOrDefault(item => item.SelectionKey == selectionKey);
                        if (current is not null) _viewModel.SelectRecommendationCommand.Execute(current);
                    }
                    if (Dispatcher.IsDispatchRequired) Dispatcher.Dispatch(SelectPin); else SelectPin();
                };
                _pinHandlers[pin] = handler;
                _pinsBySelectionKey[selectionKey] = pin;
                pin.MarkerClicked += handler;
                _map.Pins.Add(pin);
            }
            else
            {
                pin.Label = recommendation.Title;
                pin.Address = recommendation.Neighborhood;
                if (pin.Location.Latitude != (double)recommendation.Latitude
                    || pin.Location.Longitude != (double)recommendation.Longitude)
                    pin.Location = new Location((double)recommendation.Latitude, (double)recommendation.Longitude);
            }

            var wasSelected = pin.IsSelected;
            pin.IsSelected = selectionKey == _viewModel.SelectedRecommendation?.SelectionKey;
            if (wasSelected != pin.IsSelected) pin.Handler?.UpdateValue(nameof(RecommendationMapPin.IsSelected));
#if ANDROID
            // Android applies MarkerOptions when creating a marker, not to the displayed marker.
            if (wasSelected != pin.IsSelected)
            {
                _map.Pins.Remove(pin);
                _map.Pins.Add(pin);
            }
#endif
#if IOS || MACCATALYST
            UpdateApplePinSelection(pin);
#endif
        }


        if (moveToBounds && !_hasRenderedPins)
        {
            MoveToRecommendationBounds(_viewModel.MapRecommendations);
        }

        _hasRenderedPins = _map.Pins.Count > 0;
        update.Dispose(); // Include the single native rebuild in the rendering measurement.
        stopwatch.Stop();
        _logger.LogInformation(
            "Map pins refreshed in {ElapsedMs}ms. Pins={PinCount}.",
            stopwatch.Elapsed.TotalMilliseconds,
            _viewModel.MapRecommendations.Count);
    }

    private void TryRefreshMapPins(bool moveToBounds = true)
    {
        if (!_isSubscribedToRecommendations) return;
        try
        {
            RefreshMapPins(moveToBounds);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not render map pins.");
            _viewModel.ErrorMessage = LocalizationResourceManager.Instance["MapLoadError"];
        }
    }

    private void MoveToRecommendationBounds(IReadOnlyCollection<RecommendationDto> recommendations)
    {
        if (recommendations.Count == 0)
        {
            return;
        }

        var centerLatitude = recommendations.Average(recommendation => (double)recommendation.Latitude);
        var centerLongitude = recommendations.Average(recommendation => (double)recommendation.Longitude);

        var maxLatitudeDelta = recommendations.Max(recommendation => Math.Abs((double)recommendation.Latitude - centerLatitude));
        var maxLongitudeDelta = recommendations.Max(recommendation => Math.Abs((double)recommendation.Longitude - centerLongitude));
        var radiusKm = Math.Max(2, Math.Max(maxLatitudeDelta, maxLongitudeDelta) * 140);

        _map.MoveToRegion(MapSpan.FromCenterAndRadius(
            new Location(centerLatitude, centerLongitude),
            Distance.FromKilometers(radiusKm)));
    }

    private void FocusRecommendation(RecommendationDto? recommendation)
    {
        if (_focusedSelectionKey == recommendation?.SelectionKey) return;
        _focusedSelectionKey = recommendation?.SelectionKey;
        if (recommendation is null)
        {
            return;
        }

        var location = new Location((double)recommendation.Latitude, (double)recommendation.Longitude);
        _map.MoveToRegion(MapSpan.FromCenterAndRadius(
            location,
            Distance.FromKilometers(1.2)));
    }

    private void TryFocusRecommendation(RecommendationDto? recommendation)
    {
        if (!_isSubscribedToRecommendations) return;
        try
        {
            FocusRecommendation(recommendation);
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "Could not focus the selected map recommendation.");
        }
    }

#if IOS || MACCATALYST
    private void UpdateApplePinSelection(RecommendationMapPin pin)
    {
        if (_map.Handler?.PlatformView is not MKMapView nativeMap
            || pin.MarkerId is not IMKAnnotation annotation
            || nativeMap.ViewForAnnotation(annotation) is not MKAnnotationView annotationView)
        {
            return;
        }

        ApplyPinImage(annotationView, pin.IsSelected);
    }

    private static void ApplyPinImage(MKAnnotationView annotation, bool selected)
    {
        var style = FreeMapPinStyle.ForCatalog(selected);
        annotation.Image = UIImage.FromBundle(style.ImageName + ".png");
        annotation.CenterOffset = new CoreGraphics.CGPoint(0, -(annotation.Image?.Size.Height ?? 48) / 2);
        annotation.ZPriority = annotation.SelectedZPriority = 100 + style.Priority;
    }

    private void OnMapHandlerChanged(object? sender, EventArgs e)
    {
        if (_map.Handler?.PlatformView is not MKMapView nativeMap)
        {
            return;
        }

        nativeMap.GetViewForAnnotation = CreateAnnotationView;
    }

    private MKAnnotationView? CreateAnnotationView(MKMapView mapView, IMKAnnotation annotation)
    {
        if (annotation is MKUserLocation)
        {
            return null;
        }

        var pin = _map.Pins
            .OfType<RecommendationMapPin>()
            .FirstOrDefault(candidate => ReferenceEquals(candidate.MarkerId, annotation));
        var reuseIdentifier = pin?.IsSelected == true
            ? "selectedRecommendationPin"
            : "recommendationPin";
        var annotationView = mapView.DequeueReusableAnnotation(reuseIdentifier)
            ?? new MKAnnotationView(annotation, reuseIdentifier);

        annotationView.Annotation = annotation;
        annotationView.CanShowCallout = false;
        // MapKit normally hides colliding annotations as the user zooms out.
        // These pins are the catalog itself, so keep every marker visible and
        // prevent MapKit from grouping them under a clustering identifier.
        annotationView.DisplayPriority = MKFeatureDisplayPriority.Required;
        annotationView.ClusteringIdentifier = null;
        ApplyPinImage(annotationView, pin?.IsSelected == true);

        return annotationView;
    }
#endif
#endif

    private void OnRecommendationTapped(object? sender, TappedEventArgs e)
    {
        DismissSearchKeyboard();
        if ((sender as BindableObject)?.BindingContext is RecommendationDto recommendation)
        {
            _viewModel.SelectRecommendationCommand.Execute(recommendation);
        }
    }

    private async void OnSearchSubmitted(object? sender, EventArgs e) => await SubmitSearchAsync();

    private async Task SubmitSearchAsync()
    {
        try
        {
            CancelSearchDebounce();
            DismissSearchKeyboard();
            await _viewModel.SearchCommand.ExecuteAsync(null);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Map search submission failed.");
            _viewModel.StatusMessage = LocalizationResourceManager.Instance["MapSearchFailed"];
        }
    }

    private async void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
    {
        CancelSearchDebounce();
        if (!PlaceSearch.IsFocused)
        {
            return;
        }

        var expectedText = e.NewTextValue ?? string.Empty;
        var debounce = new CancellationTokenSource();
        _searchDebounce = debounce;
        try
        {
            await Task.Delay(250, debounce.Token);
            if (!debounce.IsCancellationRequested
                && PlaceSearch.IsFocused
                && string.Equals(PlaceSearch.Text ?? string.Empty, expectedText, StringComparison.Ordinal))
            {
                await _viewModel.SearchCommand.ExecuteAsync(null);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected while the user continues typing or leaves the page.
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Map search failed while typing.");
            _viewModel.StatusMessage = LocalizationResourceManager.Instance["MapSearchFailed"];
        }
        finally
        {
            if (ReferenceEquals(_searchDebounce, debounce))
            {
                _searchDebounce = null;
            }
            debounce.Dispose();
        }
    }

    private void OnOpenSearchClicked(object? sender, EventArgs e)
    {
        if (RecommendationBrowser.IsVisible) { OnCloseSearchClicked(sender, e); return; }
        _viewModel.ResetSelection();
        QueryRow.IsVisible = false;
        RecommendationBrowser.IsVisible = true;
        Dispatcher.Dispatch(() =>
        {
            if (RecommendationBrowser.IsVisible) PlaceSearch.Focus();
        });
    }

    private async void OnCloseSearchClicked(object? sender, EventArgs e)
    {
        var pending = _searchDebounce is not null;
        CloseSearch();
        if (pending) await SubmitSearchAsync();
    }

    private void CloseSearch()
    {
        if (!RecommendationBrowser.IsVisible) return;
        CancelSearchDebounce();
        DismissSearchKeyboard();
        RecommendationBrowser.IsVisible = false;
        QueryRow.IsVisible = !string.IsNullOrWhiteSpace(_viewModel.SearchText);
    }

    private async void OnClearSearchClicked(object? sender, EventArgs e)
    {
        _viewModel.SearchText = string.Empty;
        await SubmitSearchAsync();
    }

    private void OnCityTabLoaded(object? sender, EventArgs e)
    {
        if (sender is Button button) SizeCityTab(button);
    }

    private void SizeCityTab(Button button)
    {
        var count = _viewModel?.CityFilters.Count ?? 0;
        if (RootLayout.Width > 0 && count > 0)
            button.MinimumWidthRequest = Math.Max(86, Math.Floor((RootLayout.Width - 48) / count));
    }

    private void OnPageLayoutSizeChanged(object? sender, EventArgs e)
    {
        foreach (var button in CityTabs.Children.OfType<Grid>().SelectMany(row => row.Children).OfType<Button>())
            SizeCityTab(button);
        if (RootLayout.Height > 0)
            RecommendationPreviewScroll.MaximumHeightRequest = EditorialUi.MapSheetBodyHeight(
                RootLayout.Height - Math.Max(0, MapHeader.Height));
    }

    private void CancelSearchDebounce()
    {
        var debounce = Interlocked.Exchange(ref _searchDebounce, null);
        if (debounce is null)
        {
            return;
        }

        debounce.Cancel();
    }

    private async void DismissSearchKeyboard()
    {
        try { await PlaceSearch.HideSoftInputAsync(CancellationToken.None); }
        catch (Exception exception) { _logger.LogDebug(exception, "Could not dismiss map search keyboard."); }
        finally { PlaceSearch.Unfocus(); }
    }

    protected override bool OnBackButtonPressed()
    {
        if (PlaceSearch.IsFocused)
        {
            DismissSearchKeyboard();
            return true;
        }
        if (RecommendationBrowser.IsVisible)
        {
            CloseSearch();
            return true;
        }
        if (_viewModel.HasSelectedRecommendation)
        {
            _viewModel.ResetSelection();
            return true;
        }
        return base.OnBackButtonPressed();
    }
}
