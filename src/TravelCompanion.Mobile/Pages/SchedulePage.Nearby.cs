using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Pages;

public partial class SchedulePage
{
    private DayNearbySheet? _nearby;
    private VisitTimeSheet? _nearbyVisit;

    private async void OnNearbyRequested(object? sender, EventArgs e) => await OpenNearbyAsync(null);

    private async Task OpenNearbyAsync(DayGap? gap)
    {
        if (_dayMap is null || _nearby != null || !_dayStripActive || !MapHost.IsVisible ||
            _viewModel.SelectedDayFilter is not { IsLocked: false }) return;
        var version = _appearanceVersion;
        var schedule = _viewModel.NearbySchedule;
        var day = _viewModel.SelectedDayFilter.Date;
        if (!await _dayMap.WaitForDayAsync() || version != _appearanceVersion || _nearby != null
            || !MapHost.IsVisible || !ItineraryContent.IsVisible || _viewModel.SelectedDayFilter?.Date != day
            || schedule?.TripId != _viewModel.NearbySchedule?.TripId
            || gap != null && !_viewModel.Agenda.Any(row => row.Gap == gap)) return;
        _dayMap.SetSheetOpen(true);
        var sheet = new DayNearbySheet(_dayMap, _viewModel, gap, CloseNearby, OpenNearbyVisitAsync);
        _nearby = sheet;
        MapHost.Add(sheet);
        await sheet.LoadAsync();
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
