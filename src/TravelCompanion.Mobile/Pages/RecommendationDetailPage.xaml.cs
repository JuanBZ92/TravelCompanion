using System.ComponentModel;
using TravelCompanion.Mobile.Controls;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;
#if !WINDOWS
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Maps;
#endif

namespace TravelCompanion.Mobile.Pages;

public partial class RecommendationDetailPage : ContentPage
{
    private readonly RecommendationDetailViewModel _viewModel;
    private readonly AuthSessionService _sessions = MauiProgram.Services.GetRequiredService<AuthSessionService>();
    private readonly CatalogAccessWatch _access;
    private bool _visible;
    private VisitTimeSheet? _sheet;
    private byte[]? _displayed;
#if !WINDOWS
    private BatchedMap? _map;
    private (string Id, decimal Latitude, decimal Longitude)? _pin;
#endif

    public RecommendationDetailPage() : this(MauiProgram.Services.GetRequiredService<RecommendationDetailViewModel>()) { }

    public RecommendationDetailPage(RecommendationDetailViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _access = new(this, CheckAccess);
    }

    internal async Task ShowTimeSheetAsync(RecommendationDto place)
    {
        CheckAccess();
        if (!_visible || _sheet is not null || _viewModel.Recommendation?.SelectionKey != place.SelectionKey) return;
        var editor = MauiProgram.Services.GetRequiredService<ItineraryItemEditorViewModel>();
        editor.DismissSheet = CloseSheet;
        _sheet = new VisitTimeSheet { BindingContext = editor, ZIndex = 5 };
        Grid.SetRowSpan(_sheet, 2);
        DetailRoot.Add(_sheet);
        await editor.InitializePlaceAsync(place, _viewModel.VisitDate, gap: _viewModel.VisitGap);
    }

    private void CheckAccess()
    {
        _viewModel.CheckAccess();
        if (_sheet?.BindingContext is ItineraryItemEditorViewModel editor &&
            (!editor.PlaceSessionCurrent || !_viewModel.IsUnlocked)) CloseSheet();
    }

    private void CloseSheet()
    {
        if (_sheet is not { BindingContext: ItineraryItemEditorViewModel editor } sheet) return;
        _sheet = null;
        editor.DismissSheet = null;
        editor.StopSheet();
        DetailRoot.Children.Remove(sheet);
        _viewModel.RefreshFavorite();
    }

    protected override bool OnBackButtonPressed()
    {
        if (_sheet is null) return base.OnBackButtonPressed();
        if (_sheet.TryBack()) return true;
        CloseSheet();
        return true;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (_visible) return;
        _visible = true;
        _viewModel.PropertyChanged += OnDetailChanged;
        _sessions.StateChanged += OnSessionChanged;
        LocalizationResourceManager.Instance.CultureChanged += OnCultureChanged;
        _access.Start();
        _viewModel.Resume();
        RefreshHeader();
    }

    protected override void OnDisappearing()
    {
        _visible = false;
        CloseSheet();
        _access.Stop();
        _sessions.StateChanged -= OnSessionChanged;
        LocalizationResourceManager.Instance.CultureChanged -= OnCultureChanged;
        _viewModel.PropertyChanged -= OnDetailChanged;
        _viewModel.Pause();
        ClearHeader();
        base.OnDisappearing();
    }

    private void OnSessionChanged(object? sender, EventArgs e) =>
        Dispatcher.Dispatch(() => { if (_visible) CheckAccess(); });

    private void OnCultureChanged(object? sender, EventArgs e) =>
        Dispatcher.Dispatch(() => { if (_visible) _viewModel.RefreshLabels(); });

    private void OnDetailChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RecommendationDetailViewModel.Recommendation)
            or nameof(RecommendationDetailViewModel.Photo) or nameof(RecommendationDetailViewModel.IsLoadingDetail))
            RefreshHeader();
    }

    private void ClearHeader()
    {
        _displayed = null;
        PlaceImage.Source = null;
        PlaceImage.IsVisible = MapContainer.IsVisible = MapFallback.IsVisible = false;
#if !WINDOWS
        _map?.Pins.Clear();
        _pin = null;
#endif
    }

    private void RefreshHeader()
    {
        if (!_visible) return;
        if (_viewModel.Recommendation is not { } place)
        {
            ClearHeader();
            Hero.HeightRequest = 108;
            return;
        }

        if (_viewModel.Photo is { } photo)
        {
            if (ReferenceEquals(_displayed, photo)) return;
            ClearHeader();
            _displayed = photo;
            Hero.HeightRequest = 380;
            PlaceImage.Source = ImageSource.FromStream(() => new MemoryStream(photo, writable: false));
            PlaceImage.IsVisible = true;
            return;
        }

        if (_displayed is not null) ClearHeader();
        // Keep the entire 225 dp map, including the native attribution, above the rounded sheet.
        Hero.HeightRequest = 225 + 26;
#if !WINDOWS
        var target = (place.SelectionKey, place.Latitude, place.Longitude);
        if (_pin == target) return;
        ClearHeader();
        if (place.Latitude is >= -90 and <= 90 && place.Longitude is >= -180 and <= 180
            && (place.Latitude != 0 || place.Longitude != 0))
        {
            try
            {
                if (_map is null)
                {
                    _map = new BatchedMap { MapType = MapType.Street, IsShowingUser = false };
                    _map.BindNativeTheme();
                    MapContainer.Add(_map);
#if ANDROID
                    MapContainer.Add(new Platforms.Android.MapZoomControls(_map));
#endif
                }
                MapContainer.IsVisible = true;
                var location = new Location((double)place.Latitude, (double)place.Longitude);
                _map.Pins.Add(new Pin { Label = place.Title, Address = place.Neighborhood, Type = PinType.Place, Location = location });
                _map.MoveToRegion(MapSpan.FromCenterAndRadius(location, Distance.FromKilometers(1.2)));
                _pin = target;
                return;
            }
            catch (Exception ex)
            {
                ClientDiagnostics.Record("place_map_failed", exception: ex);
                MapContainer.IsVisible = false;
            }
        }
#endif
        MapFallback.IsVisible = true;
    }

    private async void OnBackClicked(object? sender, EventArgs e)
    {
        if (_visible && sender is ImageButton { IsEnabled: true } button)
        {
            button.IsEnabled = false;
            try { await Shell.Current.GoToAsync(".."); }
            finally { button.IsEnabled = true; }
        }
    }
}
