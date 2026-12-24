using System.ComponentModel;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Pages;

public partial class MapPage : ContentPage
{
    private readonly ExploreViewModel _model;
    private readonly CatalogAccessWatch _watch;
    private ExploreMapPanel? _map;
    private bool _visible;
    private bool _openingPass;
    private bool _collapsed;
    private bool _queued;
    private string? _lastCity;
    private CancellationTokenSource? _debounce;

    public MapPage() : this(MauiProgram.Services.GetRequiredService<ExploreViewModel>()) { }

    public MapPage(ExploreViewModel model)
    {
        _model = model;
        _watch = new(this, model.CheckAccess);
        InitializeComponent();
        BindingContext = model;
        var swipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Up };
        swipe.Swiped += OnExpandClicked;
        Sheet.GestureRecognizers.Add(swipe);
        var down = new SwipeGestureRecognizer { Direction = SwipeDirection.Down };
        down.Swiped += (_, _) => { if (model.ShowMap) { CloseOverlap(); _collapsed = true; LayoutSheet(); } };
        Sheet.GestureRecognizers.Add(down);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _visible = true;
        _model.PropertyChanged -= OnChanged;
        _model.PropertyChanged += OnChanged;
        _watch.Start();
        await _model.ActivateAsync();
        Render();
    }

    protected override void OnDisappearing()
    {
        _visible = false;
        CloseOverlap();
        _watch.Stop();
        _model.PropertyChanged -= OnChanged;
        CancelSearch();
        _model.Deactivate();
        base.OnDisappearing();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExploreViewModel.Results)) CloseOverlap();
        if (e.PropertyName == nameof(ExploreViewModel.Query)) ScheduleSearch();
        if (e.PropertyName != nameof(ExploreViewModel.ShowMap) || _queued) return;
        _queued = true;
        Dispatcher.Dispatch(() => { _queued = false; Render(); });
    }

    private void Render()
    {
        if (!_visible) return;
        if (!_model.ShowMap || _model.ShowLocked || _lastCity != _model.City?.Slug) CloseOverlap();
        if (_model.City is not { } city)
        {
            _map?.Clear();
            _lastCity = null;
            return;
        }
        if (_lastCity != city.Slug)
        {
            _lastCity = city.Slug;
            _collapsed = false;
        }
        EditorialUi.SetSegmentSelected(ListMode, _model.ShowList);
        EditorialUi.SetSegmentSelected(MapMode, _model.ShowMap);
        foreach (var chip in Filters.Children.OfType<Button>())
        {
            var selected = (string)chip.CommandParameter == _model.Filter.ToString();
            chip.SetDynamicResource(BackgroundColorProperty, selected ? "RevAction" : "RevCard");
            chip.SetDynamicResource(Button.TextColorProperty, selected ? "RevActionText" : "RevInk");
            if (chip.CommandParameter is "Saved")
                chip.SetAppTheme<ImageSource>(Button.ImageSourceProperty, selected ? "rev_saved_night.png" : "rev_bookmark.png",
                    selected ? "rev_saved.png" : "rev_bookmark_night.png");
        }
        LayoutSheet();
        if (_model.ShowMap)
        {
            if (_map == null)
            {
                _map = new ExploreMapPanel();
                _map.Selected += OnMarkerSelected;
                _map.OverlapSelected += ShowOverlap;
                MapHost.Add(_map);
            }
            _map.SetHeaderHeight(Header.Height);
            _map.Render(_model.Results, city.Slug, _model.Selected?.Key);
        }
    }

    private void OnMarkerSelected(ExplorePlace place)
    {
        if (!_visible || !_model.ShowMap) return;
        CloseOverlap();
        _model.OpenPlaceCommand.Execute(place);
    }

    private void ShowOverlap(ExplorePlace[] choices, int index)
    {
        if (!_visible || !_model.ShowMap) return;
        if (_model.ShowLocked) _model.CloseLocked();
        _collapsed = false;
        Overlap.Content = MapPlaceCards.Create(choices, index,
            row => row.Locked ? EditorialUi.TextResource("ExplorePassPlace") : row.Title,
            row => row.Locked ? EditorialUi.TextResource("ExploreLockedBody") : row.Meta,
            row => { OnMarkerSelected(row); return Task.CompletedTask; }, CloseOverlap);
        Overlap.IsVisible = true;
        LayoutSheet();
    }

    private void CloseOverlap()
    {
        if (!Overlap.IsVisible) return;
        Overlap.IsVisible = false;
        Overlap.Content = null;
        LayoutSheet();
    }

    private void OnCitySizeChanged(object? sender, EventArgs e)
    {
        if (_model.ShowMap) _map?.SetHeaderHeight(Header.Height);
        LayoutSheet();
    }

    private void LayoutSheet()
    {
        if (!_model.InCity) return;
        var height = PageLayout.Height - Header.Height;
        if (height <= 0) return;
        Grid.SetRow(Sheet, _model.ShowList ? 1 : 2);
        Sheet.HeightRequest = _model.ShowList ? -1 : _collapsed ? 54 : Math.Min(318, height * .47);
        Rows.IsVisible = !Overlap.IsVisible && (!_collapsed || _model.ShowList);
        LockedSheet.MaximumHeightRequest = _model.ShowList ? height : Math.Max(100, height * .72);
        SemanticProperties.SetDescription(ExpandButton, EditorialUi.TextResource(_collapsed ? "ExploreShowMore" : "ExploreShowList"));
    }

    private void OnCityClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { BindingContext: ExploreCity city }) return;
        HideSearch();
        _model.OpenCity(city);
    }

    private void OnListClicked(object? sender, EventArgs e)
    {

        _model.ToggleList(true);
    }

    private void OnMapClicked(object? sender, EventArgs e)
    {

        _model.ToggleList(false);
    }

    private void OnExpandClicked(object? sender, EventArgs e)
    {
        if (!_model.ShowMap) return;
        if (_collapsed) { _collapsed = false; LayoutSheet(); }
        else OnListClicked(sender, e);
    }

    private void OnFilterClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string key } && Enum.TryParse<ExploreFilter>(key, out var filter))
        {
            _collapsed = false;
            _model.SetFilter(filter);
        }
    }

    private void OnCloseLocked(object? sender, EventArgs e)
    {
        _model.CloseLocked();

    }

    private async void OnPassClicked(object? sender, EventArgs e)
    {
        if (_openingPass || !_visible || !_model.ShowLocked) return;
        _openingPass = true;
        try { await PaywallNavigation.OpenAsync(PaywallEntryPoint.Map); }
        finally { _openingPass = false; }
    }

    private void OnFreeClicked(object? sender, EventArgs e)
    {
        OnCloseLocked(sender, e);
        _collapsed = false;
        _model.SetFilter(ExploreFilter.Free);
    }

    private async void OnRetryClicked(object? sender, EventArgs e)
    {
        if (!_visible || _model.IsBusy) return;
        if (_model.ShowEmpty) { HideSearch(); _model.SetFilter(ExploreFilter.All); }
        await _model.ActivateAsync(refresh: true);
        Render();
    }

    private void OnSearchClicked(object? sender, EventArgs e)
    {
        if (SearchBox.IsVisible) HideSearch();
        else
        {
            _model.CloseLocked();
            SearchBox.IsVisible = true;
            Dispatcher.Dispatch(() => SearchEntry.Focus());
        }
    }

    private void OnClearClicked(object? sender, EventArgs e) => HideSearch();

    private void HideSearch()
    {
        SearchEntry.Unfocus();
        SearchBox.IsVisible = false;
        _model.Query = "";
        CancelSearch();
    }

    private void CancelSearch()
    {
        _debounce?.Cancel();
        _debounce?.Dispose();
        _debounce = null;
    }

    private async void ScheduleSearch()
    {
        CancelSearch();
        if (!_visible || _model.Query.Trim().Length < 3 || _model.AtCities || _model.IsFree) return;
        _debounce = new();
        var ct = _debounce.Token;
        try
        {
            await Task.Delay(420, ct);
            if (!ct.IsCancellationRequested && _visible) await _model.SearchExternalAsync();
        }
        catch (OperationCanceledException) { }
    }

    private async void OnSubmitted(object? sender, EventArgs e)
    {
        CancelSearch();
        SearchEntry.Unfocus();
        if (_visible) await _model.SearchExternalAsync();
    }

    private void OnBackClicked(object? sender, EventArgs e)
    {
        if (!CloseOverlay()) _model.ReturnToCities();
    }

    private bool CloseOverlay()
    {
        if (Overlap.IsVisible) { CloseOverlap(); return true; }
        if (_model.ShowLocked) { OnCloseLocked(this, EventArgs.Empty); return true; }
        if (SearchBox.IsVisible) { HideSearch(); return true; }
        return false;
    }

    protected override bool OnBackButtonPressed()
    {
        if (CloseOverlay()) return true;
        if (!_model.InCity) return base.OnBackButtonPressed();
        _model.ReturnToCities();
        return true;
    }
}
