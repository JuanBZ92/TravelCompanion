using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Pages;

public partial class DepartureCover : ContentView
{
    public event EventHandler? ItineraryRequested;
    public event EventHandler? ReservationsRequested;

    public DepartureCover() => InitializeComponent();

    private void OnItineraryClicked(object? sender, EventArgs e) => Request(ItineraryRequested);
    private void OnReservationsClicked(object? sender, EventArgs e) => Request(ReservationsRequested);

    private void Request(EventHandler? action)
    {
        if (BindingContext is not ScheduleViewModel model) return;
        model.RefreshDepartureCover();
        if (model.ShowDepartureCover) action?.Invoke(this, EventArgs.Empty);
    }
}
