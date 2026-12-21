using System.ComponentModel;
using TravelCompanion.Mobile.Services;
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
    private bool _openingAction;

    private bool Active(ScheduleItemDto item) =>
        _isSubscribed && _viewModel.IsCurrent && ReferenceEquals(item, _viewModel.ScheduleItem);

    private async void OnOptionsClicked(object? sender, EventArgs e)
    {
        if (_openingAction || _viewModel.ScheduleItem is not { } item || !Active(item)) return;
        _openingAction = true;
        try
        {
            var text = LocalizationResourceManager.Instance;
            var edit = text["CommonEdit"];
            var link = text["UxLinkDocument"];
            var options = new List<string>();
            if (_viewModel.CanEditItem && Navigation.ModalStack.Count == 0) options.Add(edit);
            if (_viewModel.CanLinkDocument) options.Add(link);
            if (options.Count == 0) return;
            var choice = await DisplayActionSheetAsync(text["UxMoreActions"], text["CommonCancel"], null, options.ToArray());
            if (!Active(item)) return;
            if (choice == link && _viewModel.CanLinkDocument)
                await _viewModel.LinkDocumentCommand.ExecuteAsync(null);
            else if (choice == edit && _viewModel.CanEditItem && Navigation.ModalStack.Count == 0)
                await Shell.Current.GoToAsync(nameof(ItineraryItemEditorPage),
                    new ShellNavigationQueryParameters { ["ScheduleItem"] = item });
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (Active(item)) await DisplayAlertAsync("YUKU", EditorialUi.TextResource("TripSearchOpenFailed"), EditorialUi.TextResource("UxOk"));
        }
        finally { _openingAction = false; }
    }

    private async void OnRouteClicked(object? sender, EventArgs e)
    {
        if (_openingAction || _viewModel.ScheduleItem is not { } item || !Active(item) || !_viewModel.CanPlanRoute) return;
        _openingAction = true;
        try
        {
            var services = MauiProgram.Services;
            var sessions = services.GetRequiredService<AuthSessionService>();
            var route = await _viewModel.GetRouteContextAsync(services.GetRequiredService<BuilderTripStore>());
            if (!Active(item) || !_viewModel.CanPlanRoute) return;
            if (route is not { } context)
            {
                await DisplayAlertAsync("YUKU", EditorialUi.TextResource("RoutePlannerUnavailable"), EditorialUi.TextResource("UxOk"));
                return;
            }
            await Navigation.PushModalAsync(new RoutePlannerPage(item, context.Hotel, context.Schedule.Items,
                context.Schedule.TimeZoneId, sessions, services.GetRequiredService<TravelCompanionApiClient>(),
                services.GetRequiredService<ILocationService>(),
                () => _viewModel.IsCurrent && ReferenceEquals(_viewModel.ScheduleItem, item)));
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (Active(item)) await DisplayAlertAsync("YUKU", EditorialUi.TextResource("RoutePlannerUnavailable"), EditorialUi.TextResource("UxOk"));
        }
        finally { _openingAction = false; }
    }

    private async void OnExpenseClicked(object? sender, EventArgs e)
    {
        if (_openingAction || _viewModel.ScheduleItem is not { } item || !Active(item)) return;
        _openingAction = true;
        try
        {
            var store = MauiProgram.Services.GetRequiredService<Services.ExpenseStore>(); var scope = store.Scope();
            var book = await store.ReadAsync(scope);
            if (!Active(item) || !store.IsCurrent(scope)) return;
            await Navigation.PushModalAsync(new ExpenseEditorPage(scope, book, activity: new ExpenseActivityDto(item.Id, item.Title, item.Date,
                item.Type == Shared.ReservationType.Lodging ? ExpenseCategory.Accommodation : item.Type == Shared.ReservationType.Flight ? ExpenseCategory.Flights : ExpenseCategory.Other)));
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            ClientDiagnostics.Record("expense_open_failed", exception: exception);
            if (Active(item)) await DisplayAlertAsync("YUKU", EditorialUi.TextResource("UxExpenseOpenFailed"), EditorialUi.TextResource("UxOk"));
        }
        finally { _openingAction = false; }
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

    protected override void OnTripAccessChanged() => _viewModel.CheckEditorialAccess();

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
        MapContainer.IsVisible = false;
        _map.Pins.Clear();
        if (item is null || !Active(item) || !_viewModel.CanOpenMaps) return;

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
            if (requestVersion != _mapRequestVersion || location is null || !Active(item))
            {
                return;
            }

            SemanticProperties.SetDescription(_map, _viewModel.MapDescription);
            _map.Pins.Add(CreatePin(item, location));
            MapContainer.IsVisible = true;
            _map.MoveToRegion(MapSpan.FromCenterAndRadius(location, Distance.FromKilometers(1.2)));
        }
        catch
        {
            if (requestVersion != _mapRequestVersion) return;
            MapContainer.IsVisible = false;
        }
#else
        await Task.CompletedTask;
#endif
    }

    private async void OnBackClicked(object? sender, EventArgs e)
    {
        if (_openingAction || !_isSubscribed) return;
        _openingAction = true;
        try
        {
            if (Navigation.ModalStack.LastOrDefault() == this) await Navigation.PopModalAsync();
            else await Shell.Current.GoToAsync("..");
        }
        finally { _openingAction = false; }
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
