using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;
using System.ComponentModel;

namespace TravelCompanion.Mobile.Pages;

public partial class BuilderSetupPage : ContentPage
{
    private readonly BuilderSetupViewModel _viewModel;
    private readonly SuggestionInputScroller _suggestionScroller;
    private void OnSuggestionFocused(object? sender, FocusEventArgs e) => _suggestionScroller.Focus(sender, e);
    private void OnSuggestionsSizeChanged(object? sender, EventArgs e) => _suggestionScroller?.Refresh();

    public BuilderSetupPage(BuilderSetupViewModel viewModel)
    {
        InitializeComponent();
        _suggestionScroller = new(FormScroll);
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.PropertyChanged -= OnValidationChanged;
        _viewModel.PropertyChanged += OnValidationChanged;
        if (!_viewModel.HasLoaded) await _viewModel.LoadSetupCommand.ExecuteAsync(null);
    }

    private void OnValidationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(_viewModel.HasError) && _viewModel.HasError)
            EditorialUi.RevealError(FormScroll, ValidationMessage);
    }

    private void OnDatesSizeChanged(object? sender, EventArgs e)
    {
        if (sender is not Grid { Width: > 0, IsVisible: true } dates || dates.Children.Count != 2) return;
        var first = (View)dates.Children[0];
        var second = (View)dates.Children[1];
        if (first.Handler is null || second.Handler is null) return;
        static double WidthFor(IView view) => view.Measure(double.PositiveInfinity, double.PositiveInfinity).Width;
        var stack = Math.Max(WidthFor(first), WidthFor(second)) * 2 + dates.ColumnSpacing > dates.Width;
        if ((Grid.GetRow(second) == 1) == stack) return;
        Grid.SetRow(second, stack ? 1 : 0);
        Grid.SetColumn(second, stack ? 0 : 1);
        Grid.SetColumnSpan(first, stack ? 2 : 1);
        Grid.SetColumnSpan(second, stack ? 2 : 1);
        dates.RowSpacing = stack ? 12 : 0;
    }

    private void OnTripFieldLoaded(object? sender, EventArgs e)
    {
        if (sender is View field) SetNativeUnderlineHidden(field, true);
    }

    private void OnTripFieldUnloaded(object? sender, EventArgs e)
    {
        if (sender is View field) SetNativeUnderlineHidden(field, false);
    }

    partial void SetNativeUnderlineHidden(View field, bool hidden);

    private void OnChangeCity(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: Entry city }) return;
        if (!city.IsFocused && !city.Focus()) return;
        city.CursorPosition = 0;
        city.SelectionLength = city.Text?.Length ?? 0;
    }

    private async void OnHotelTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not Entry { IsFocused: true, BindingContext: BuilderSegmentViewModel current }
            || current.ApplyingHotelSelection) return;
        await Task.Yield();
        if (sender is Entry { BindingContext: BuilderSegmentViewModel { ShowHotelFields: true } segment }
            && ReferenceEquals(current, segment))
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
        if (parent.Parent is Grid grid)
            foreach (var entry in grid.Children.OfType<Entry>()) entry.Unfocus();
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
