using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Pages;

public partial class SchedulePage
{
    private DayNearbySheet? _nearby;
    private VisitTimeSheet? _nearbyVisit;
    private DayNearbySelection? _returnToNearby;

    private async void OnNearbyRequested(object? sender, EventArgs e) => await OpenNearbyAsync(_viewModel.NearbySelection());

    private async Task OpenNearbyAsync(DayNearbySelection? selection)
    {
        if (selection is null || _dayMap is null || _nearby != null || !_dayStripActive || !MapHost.IsVisible) return;
        var version = _appearanceVersion;
        if (!await _dayMap.WaitForDayAsync() || version != _appearanceVersion || _nearby != null
            || !MapHost.IsVisible || !ItineraryContent.IsVisible) return;
        if (_viewModel.ResolveNearbySelection(selection, _viewModel.Agenda) is not { } current)
        {
            if (_viewModel.SelectedDayFilter?.Date == selection.Date)
                OnItinerarySectionClicked(this, EventArgs.Empty);
            return;
        }
        _dayMap.SetSheetOpen(true);
        var sheet = new DayNearbySheet(_dayMap, _viewModel, current, DismissNearby, OpenNearbyVisitAsync);
        _nearby = sheet;
        MapHost.Add(sheet);
        await sheet.LoadAsync();
    }

    private void DismissNearby()
    {
        // Publishing the new agenda invalidates the search results before the editor
        // can finish saving and navigate to the confirmed day.
        if (_nearbyVisit?.BindingContext is ItineraryItemEditorViewModel
            { IsBusy: true, Step: VisitStep.Review, PlaceSessionCurrent: true })
        {
            CloseNearby();
            return;
        }
        // A date change invalidates the old sheet. Let the new day choose its own map.
        if (_nearby is { } sheet && sheet.Selection.Date == _viewModel.SelectedDayFilter?.Date
            && (sheet.Selection.Gap is not null || _viewModel.DayStops.Count == 0))
            OnItinerarySectionClicked(this, EventArgs.Empty);
        else CloseNearby();
    }

    private async Task OpenNearbyVisitAsync(DayNearbyResult result, DayNearbyPlace entry)
    {
        if (_nearbyVisit != null || _nearby is null || _dayMap?.IsNearbyCurrent(result) != true
            || !_viewModel.CanEditSelectedDay || _viewModel.SelectedDayFilter?.Date != result.Date) return;
        var editor = MauiProgram.Services.GetRequiredService<ItineraryItemEditorViewModel>();
        editor.DismissSheet = CloseNearbyVisit;
        var sheet = new VisitTimeSheet { BindingContext = editor, ZIndex = 5 };
        _nearbyVisit = sheet;
        Grid.SetRowSpan(sheet, 2);
        ScheduleRoot.Add(sheet);
        await editor.InitializePlaceAsync(entry.Place, result.Date, gap: result.Gap);
    }

    private void CloseNearbyVisit()
    {
        if (_nearbyVisit is not { BindingContext: ItineraryItemEditorViewModel editor } sheet) return;
        _nearbyVisit = null;
        editor.DismissSheet = null;
        editor.StopSheet();
        ScheduleRoot.Children.Remove(sheet);
    }

    private void CloseNearby()
    {
        if (_nearby is not { } sheet) return;
        _nearby = null;
        sheet.Stop();
        MapHost.Children.Remove(sheet);
        _dayMap?.SetSheetOpen(false);
    }

    private void LeaveDayMap()
    {
        CloseNearbyVisit();
        CloseNearby();
        _dayMap?.Deactivate();
    }
}
