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
    private void OnSessionChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(() =>
    {
        _viewModel.RefreshDestinations();
        CloseStaleSetup();
    });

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

    private void OnDestinationSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not CollectionView list || e.CurrentSelection.FirstOrDefault() is not BuilderDestination choice) return;
        list.SelectedItem = null;
        _viewModel.SelectDestinationCommand.Execute(choice);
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
        _viewModel.CloseDestinations();
        _viewModel.CancelHotelSearches();
        base.OnDisappearing();
    }

    protected override bool OnBackButtonPressed()
    {
        if (_viewModel.ChoosingDestination) { _viewModel.CloseDestinations(); return true; }
        if (!_viewModel.IsBusy) _ = _viewModel.CancelCommand.ExecuteAsync(null);
        return true;
    }
}
