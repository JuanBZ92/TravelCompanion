using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;
using System.ComponentModel;

namespace TravelCompanion.Mobile.Pages;

public partial class ItineraryItemEditorPage : ContentPage, IQueryAttributable
{
    private readonly ItineraryItemEditorViewModel _viewModel;
    private readonly SuggestionInputScroller _suggestionScroller;
    private void OnSuggestionFocused(object? sender, FocusEventArgs e) => _suggestionScroller.Focus(sender, e);

    public ItineraryItemEditorPage(ItineraryItemEditorViewModel viewModel)
    {
        InitializeComponent();
        _suggestionScroller = new(FormScroll);
        BindingContext = _viewModel = viewModel;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _viewModel.ReturnToDayReview = query.TryGetValue("ReturnToDayReview", out var returnValue) && returnValue is true;
        if (query.TryGetValue("Recommendation", out var value) && value is RecommendationDto recommendation)
        {
            var initialDate = query.TryGetValue("Date", out var dateValue) && dateValue is DateOnly date
                ? date
                : (DateOnly?)null;
            var suggestedStartTime = query.TryGetValue("SuggestedStartTime", out var timeValue) && timeValue is TimeOnly time
                ? time
                : (TimeOnly?)null;
            MainThread.BeginInvokeOnMainThread(
                async () => await _viewModel.InitializeAsync(recommendation, initialDate, suggestedStartTime));
        }
        else if (query.TryGetValue("Date", out var dateValue) && dateValue is DateOnly date
            && query.TryGetValue("PeriodKey", out var periodValue) && periodValue is string periodKey)
        {
            MainThread.BeginInvokeOnMainThread(async () => await _viewModel.InitializeManualAsync(date, periodKey));
        }
        else if (query.TryGetValue("ScheduleItem", out var itemValue) && itemValue is ScheduleItemDto item)
        {
            MainThread.BeginInvokeOnMainThread(async () => await _viewModel.InitializeExistingAsync(item));
        }
    }

    private void OnChangePlaceClicked(object? sender, EventArgs e)
    {
        _viewModel.ChangePlaceCommand.Execute(null);
        Dispatcher.Dispatch(() =>
        {
            if (!PlaceEntry.Focus()) return;
            PlaceEntry.CursorPosition = 0;
            PlaceEntry.SelectionLength = PlaceEntry.Text?.Length ?? 0;
        });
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
    }

    private void OnValidationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(_viewModel.HasError) && _viewModel.HasError)
            EditorialUi.RevealError(FormScroll, ValidationMessage);
    }

    protected override void OnDisappearing()
    {
        _viewModel.PropertyChanged -= OnValidationChanged;
        _suggestionScroller.Stop();
        _viewModel.CancelLoading();
        _viewModel.CancelPlaceSearches();
        base.OnDisappearing();
    }
}
