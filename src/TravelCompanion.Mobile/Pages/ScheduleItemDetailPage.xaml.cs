using System.ComponentModel;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

#if !WINDOWS
using MauiMap = Microsoft.Maui.Controls.Maps.Map;
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Maps;
#endif

namespace TravelCompanion.Mobile.Pages;

public partial class ScheduleItemDetailPage : TripScopedPage
{
    private async void OnExpenseClicked(object? sender, EventArgs e)
    {
        if (_viewModel.ScheduleItem is not { } item) return;
        try
        {
            var store = MauiProgram.Services.GetRequiredService<Services.ExpenseStore>(); var scope = store.Scope();
            var book = await store.ReadAsync(scope);
            await Navigation.PushModalAsync(new ExpenseEditorPage(scope, book, activity: new ExpenseActivityDto(item.Id, item.Title, item.Date,
                item.Type == Shared.ReservationType.Lodging ? ExpenseCategory.Accommodation : item.Type == Shared.ReservationType.Flight ? ExpenseCategory.Flights : ExpenseCategory.Other)));
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) { Services.ClientDiagnostics.Record("expense_open_failed", exception: exception); await DisplayAlertAsync("YUKU", EditorialUi.TextResource("UxExpenseOpenFailed"), EditorialUi.TextResource("UxOk")); }
    }
    private readonly ScheduleItemDetailViewModel _viewModel;
    private CatalogAccessWatch? _accessWatch;
    private int _mapRequestVersion;
    private bool _isSubscribed;

#if !WINDOWS
    private readonly MauiMap _map;
#endif

    public ScheduleItemDetailPage()
        : this(MauiProgram.Services.GetRequiredService<ScheduleItemDetailViewModel>())
    {
    }

    public ScheduleItemDetailPage(ScheduleItemDetailViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;

#if !WINDOWS
        _map = new MauiMap
        {
            MapType = MapType.Street,
            IsShowingUser = false
        };

        MapContainer.Children.Insert(0, _map);
#if ANDROID
        MapContainer.Children.Add(new Platforms.Android.MapZoomControls(_map));
#endif
#endif
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        SubscribeToViewModel();
        (_accessWatch ??= new(this, _viewModel.CheckEditorialAccess)).Start();
        _ = _viewModel.RefreshLinkedDocumentAsync();
        _ = _viewModel.RefreshJournalAsync();
        _ = RefreshMapAsync();
    }

    protected override void OnDisappearing()
    {
        _accessWatch?.Stop();
        base.OnDisappearing();
        UnsubscribeFromViewModel();
        _mapRequestVersion++;
    }

    private void SubscribeToViewModel()
    {
        if (_isSubscribed)
        {
            return;
        }

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _isSubscribed = true;
    }

    private void UnsubscribeFromViewModel()
    {
        if (!_isSubscribed)
        {
            return;
        }

        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _isSubscribed = false;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScheduleItemDetailViewModel.ScheduleItem))
        {
            _ = RefreshMapAsync();
        }
    }

    private async Task RefreshMapAsync()
    {
#if !WINDOWS
        var requestVersion = ++_mapRequestVersion;
        var item = _viewModel.ScheduleItem;
        MapFallback.IsVisible = true;
        _map.IsVisible = false;
        _map.Pins.Clear();
        if (item is null || !_viewModel.CanOpenMaps) return;

        try
        {
            Location? location = _viewModel.HasCoordinates
                ? new Location((double)item.Latitude!.Value, (double)item.Longitude!.Value) : null;
#if !INTERNAL_TESTING && !INTERNAL_BETA && !TESTFLIGHT_MAIN
            if (location is null && Connectivity.Current.NetworkAccess == NetworkAccess.Internet)
                location = (await Geocoding.Default.GetLocationsAsync(item.Address))?.FirstOrDefault();
#else
            // Internal reviews must not send a traveler's address to a geocoder.
            await Task.CompletedTask;
#endif
            if (requestVersion != _mapRequestVersion || location is null)
            {
                return;
            }

            SemanticProperties.SetDescription(_map, _viewModel.MapDescription);
            _map.Pins.Add(CreatePin(item, location));
            _map.IsVisible = true;
            _map.MoveToRegion(MapSpan.FromCenterAndRadius(location, Distance.FromKilometers(1.2)));
            MapFallback.IsVisible = false;
        }
        catch
        {
            if (requestVersion != _mapRequestVersion) return;
            _map.IsVisible = false;
            MapFallback.IsVisible = true;
        }
#else
        await Task.CompletedTask;
#endif
    }

    private async void OnBackClicked(object? sender, EventArgs e)
    {
        if (Navigation.ModalStack.LastOrDefault() == this) await Navigation.PopModalAsync();
        else await Shell.Current.GoToAsync("..");
    }

#if !WINDOWS
    private static Pin CreatePin(ScheduleItemDto item, Location location) =>
        new()
        {
            Label = string.IsNullOrWhiteSpace(item.LocationName) ? item.Title : item.LocationName,
            Address = item.Address,
            Type = PinType.Place,
            Location = location
        };
#endif
}
