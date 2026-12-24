using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;
using System.ComponentModel;

namespace TravelCompanion.Mobile.Pages;

public partial class ItineraryItemEditorPage : ContentPage, IQueryAttributable
{
    private readonly ItineraryItemEditorViewModel _viewModel;
    private readonly SuggestionInputScroller _suggestionScroller;
    private readonly CatalogAccessWatch _access;
    private void OnSuggestionFocused(object? sender, FocusEventArgs e) => _suggestionScroller.Focus(sender, e);

    public ItineraryItemEditorPage(ItineraryItemEditorViewModel viewModel)
    {
        InitializeComponent();
        _suggestionScroller = new(FormScroll);
        BindingContext = _viewModel = viewModel;
        _access = new(this, CheckSheetAccess);
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _viewModel.ReturnToDayReview = query.TryGetValue("ReturnToDayReview", out var returnValue) && returnValue is true;
        if (query.TryGetValue("NewReservation", out var booking) && booking is true)
        {
            var selected = query.TryGetValue("Date", out var initial) && initial is DateOnly day ? day : (DateOnly?)null;
            MainThread.BeginInvokeOnMainThread(async () => await _viewModel.InitializeReservationAsync(selected));
        }
        else if (query.TryGetValue("Recommendation", out var value) && value is RecommendationDto recommendation)
        {
            var initialDate = query.TryGetValue("Date", out var dateValue) && dateValue is DateOnly date
                ? date
                : (DateOnly?)null;
            var suggestedStartTime = query.TryGetValue("SuggestedStartTime", out var timeValue) && timeValue is TimeOnly time
                ? time
                : (TimeOnly?)null;
            if (query.TryGetValue("PlaceSheet", out var quick) && quick is true)
            {
                Shell.SetNavBarIsVisible(this, false);
                var name = new Label { Style = (Style)Application.Current!.Resources["RevPlace"], Margin = 24 };
                name.SetBinding(Label.TextProperty, static (ItineraryItemEditorViewModel model) => model.PlaceName);
                Content = new Grid { Children = { name, new VisitTimeSheet() } };
                _ = _viewModel.InitializePlaceAsync(recommendation, initialDate, suggestedStartTime);
            }
            else
                MainThread.BeginInvokeOnMainThread(async () =>
                    await _viewModel.InitializeAsync(recommendation, initialDate, suggestedStartTime));
        }
        else if (query.TryGetValue("Date", out var dateValue) && dateValue is DateOnly date
            && query.TryGetValue("PeriodKey", out var periodValue) && periodValue is string periodKey)
        {
            var gap = query.TryGetValue("VisitGap", out var window) ? window as DayGap : null;
            MainThread.BeginInvokeOnMainThread(async () => await _viewModel.InitializeManualAsync(date, periodKey, gap: gap));
        }
        else if (query.TryGetValue("ScheduleItem", out var itemValue) && itemValue is ScheduleItemDto item)
        {
            MainThread.BeginInvokeOnMainThread(async () => await _viewModel.InitializeExistingAsync(item));
        }
    }

    protected override bool OnBackButtonPressed()
    {
        if (_viewModel.IsPlaceSheet && _viewModel.CanGoBack)
        {
            _viewModel.PreviousVisitStep();
            return true;
        }
        return base.OnBackButtonPressed();
    }

    private async void OnPlaceTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not Entry { IsFocused: true } || _selectingPlace) return;
        await _viewModel.SearchPlaceSuggestionsAsync();
    }

    private bool _selectingPlace;
    private async void OnPlaceSuggestionTapped(object? sender, TappedEventArgs e)
    {
        var suggestion = e.Parameter as PlaceSuggestionDto
            ?? (sender as BindableObject)?.BindingContext as PlaceSuggestionDto;
        if (suggestion is null || _selectingPlace) return;
        _selectingPlace = true;
        PlaceEntry.Unfocus();
        try { await _viewModel.SelectPlaceAsync(suggestion); }
        finally { _selectingPlace = false; }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.PropertyChanged -= OnValidationChanged;
        _viewModel.PropertyChanged += OnValidationChanged;
        _viewModel.RefreshReminderPreview();
        _access.Start();
    }

    private void CheckSheetAccess()
    {
        if (!_viewModel.IsPlaceSheet && JournalButton.IsVisible != _viewModel.CanOpenJournal)
            _viewModel.RefreshJournalAccess();
        if (_viewModel.IsPlaceSheet && !_viewModel.PlaceSessionCurrent && !_viewModel.IsBusy)
            _viewModel.CancelCommand.Execute(null);
    }

    private void OnValidationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_viewModel.IsPlaceSheet && e.PropertyName == nameof(_viewModel.HasError) && _viewModel.HasError)
            EditorialUi.RevealError(FormScroll, ValidationMessage);
    }

    protected override void OnDisappearing()
    {
        _viewModel.PropertyChanged -= OnValidationChanged;
        _access.Stop();
        _suggestionScroller.Stop();
        _viewModel.CancelLoading();
        _viewModel.CancelPlaceSearches();
        _viewModel.OpenJournalCommand.Cancel();
        base.OnDisappearing();
    }
}
