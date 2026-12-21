using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using System.ComponentModel;

namespace TravelCompanion.Mobile.Pages;

public partial class TripFolderPanel : ContentView
{
    private readonly AuthSessionService sessions = MauiProgram.Services.GetRequiredService<AuthSessionService>();
    private TripPreparationViewModel? viewModel;
    private CatalogAccessWatch? accessWatch;
    private long contextVersion;
    public TripFolderPanel() { InitializeComponent(); BindingContext = null; }
    public async Task ActivateAsync()
    {
        Deactivate();
        contextVersion = sessions.ContextVersion;
        sessions.StateChanged += SessionChanged;
        BindingContext = viewModel = MauiProgram.Services.GetRequiredService<TripPreparationViewModel>();
        viewModel.PropertyChanged += PreparationStateChanged;
        if (Shell.Current?.CurrentPage is ContentPage page)
        {
            accessWatch = new(page, CheckAccess);
            accessWatch.Start();
        }
        await viewModel.LoadPreparationCommand.ExecuteAsync(null);
    }
    public void Deactivate()
    {
        sessions.StateChanged -= SessionChanged;
        accessWatch?.Stop();
        accessWatch = null;
        if (viewModel is not null) viewModel.PropertyChanged -= PreparationStateChanged;
        viewModel?.CancelLegacyImport();
        viewModel?.CancelLoading();
        viewModel = null;
        BindingContext = null;
    }
    private void PreparationStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModelBase.HasError) && viewModel?.HasError == true)
            EditorialUi.RevealError(PreparationError);
    }
    private void SessionChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(CheckAccess);
    private void CheckAccess()
    {
        if (contextVersion != sessions.ContextVersion || !sessions.HasSession)
            Deactivate();
        else viewModel?.CheckOfflineAccess();
    }
}
