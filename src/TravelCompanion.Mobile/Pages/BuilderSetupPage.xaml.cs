using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;
using System.ComponentModel;

namespace TravelCompanion.Mobile.Pages;

public partial class BuilderSetupPage : ContentPage
{
    private readonly BuilderSetupViewModel _viewModel;
    private readonly AuthSessionService _sessions;
    private readonly SuggestionInputScroller _suggestionScroller;
    private void OnSuggestionFocused(object? sender, FocusEventArgs e) => _suggestionScroller.Focus(sender, e);
    private void OnSuggestionsSizeChanged(object? sender, EventArgs e) => _suggestionScroller?.Refresh();

    public BuilderSetupPage(BuilderSetupViewModel viewModel, AuthSessionService sessions)
    {
        InitializeComponent();
        _sessions = sessions;
        _suggestionScroller = new(FormScroll);
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.PropertyChanged -= OnValidationChanged;
        _viewModel.PropertyChanged += OnValidationChanged;
        LocalizationResourceManager.Instance.CultureChanged -= OnCultureChanged;
        LocalizationResourceManager.Instance.CultureChanged += OnCultureChanged;
        _sessions.StateChanged -= OnSessionChanged;
        _sessions.StateChanged += OnSessionChanged;
        if (_viewModel.SessionReplaced) { CloseStaleSetup(); return; }
        if (!_viewModel.HasLoaded) await _viewModel.LoadSetupCommand.ExecuteAsync(null);
    }

    private void OnCultureChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(_viewModel.RefreshLabels);
    private void OnSessionChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(CloseStaleSetup);

    private async void CloseStaleSetup()
    {
        if (!_viewModel.SessionReplaced || !ReferenceEquals(Shell.Current.Navigation.ModalStack.LastOrDefault(), this)) return;
        _viewModel.CancelLoading();
        await BuilderSetupNavigation.CloseAsync();
    }

    private void OnValidationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(_viewModel.HasError) && _viewModel.HasError)
            EditorialUi.RevealError(FormScroll, ValidationMessage);
    }

    private async void OnHotelTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not Entry { IsFocused: true, BindingContext: BuilderSegmentViewModel current }
            || current.ApplyingHotelSelection) return;
        await Task.Yield();
        if ((sender as BindableObject)?.BindingContext is BuilderSegmentViewModel segment)
        {
            await _viewModel.SearchHotelSuggestionsAsync(segment);
            _suggestionScroller.Refresh();
        }
    }

    private void OnCityFocused(object? sender, FocusEventArgs e)
    {
        _suggestionScroller.Focus(sender, e);
        UpdateCities(sender);
    }
    private void OnCityTextChanged(object? sender, TextChangedEventArgs e) => UpdateCities(sender);
    private void UpdateCities(object? sender)
    {
        if (sender is not Entry { IsFocused: true, BindingContext: BuilderSegmentViewModel segment }) return;
        segment.CitySuggestions.Clear();
        foreach (var city in _viewModel.SuggestedCities.Where(city => System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(
                     city, segment.City.Trim(), System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0).Take(8))
            segment.CitySuggestions.Add(city);
    }

    private async void OnCityUnfocused(object? sender, FocusEventArgs e)
    {
        // Allow a suggestion tap to finish before hiding its row.
        await Task.Delay(180);
        if (sender is Entry { IsFocused: false, BindingContext: BuilderSegmentViewModel segment }) segment.CitySuggestions.Clear();
    }

    private void OnCitySuggestionTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Element { BindingContext: string city } element) return;
        var parent = element.Parent;
        while (parent is not null && parent.BindingContext is not BuilderSegmentViewModel) parent = parent.Parent;
        if (parent?.BindingContext is not BuilderSegmentViewModel segment) return;
        segment.City = city;
        segment.CitySuggestions.Clear();
        if (parent.Parent is Layout layout)
            layout.Children.OfType<Grid>().FirstOrDefault()?.Children.OfType<Entry>().FirstOrDefault()?.Unfocus();
    }

    private async void OnHotelSuggestionTapped(object? sender, TappedEventArgs e)
    {
        var suggestion = e.Parameter as PlaceSuggestionDto
            ?? (sender as BindableObject)?.BindingContext as PlaceSuggestionDto;
        if (suggestion is null) return;

        var segment = _viewModel.Segments.FirstOrDefault(candidate =>
            candidate.HotelSuggestions.Any(item => ReferenceEquals(item, suggestion)));
        if (segment is null) return;

        await _viewModel.SelectHotelAsync(segment, suggestion);
    }

    protected override void OnDisappearing()
    {
        _viewModel.PropertyChanged -= OnValidationChanged;
        LocalizationResourceManager.Instance.CultureChanged -= OnCultureChanged;
        _sessions.StateChanged -= OnSessionChanged;
        _suggestionScroller.Stop();
        foreach (var segment in _viewModel.Segments) segment.CitySuggestions.Clear();
        _viewModel.CancelHotelSearches();
        base.OnDisappearing();
    }

    protected override bool OnBackButtonPressed()
    {
        if (!_viewModel.IsBusy) _ = _viewModel.CancelCommand.ExecuteAsync(null);
        return true;
    }
}
