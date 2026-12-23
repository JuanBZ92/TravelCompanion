using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Pages;

public partial class TripPreparationPage : TripScopedPage
{
    private readonly TripPreparationViewModel _model;
    private long? _confirmedVersion;
    private bool _leaving;

    public TripPreparationPage(TripPreparationViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _model = viewModel;
    }

    internal void ShowOfflinePreparation(long version)
    {
        _confirmedVersion = version;
        FolderPanel.IsVisible = false;
        OfflinePanel.IsVisible = true;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _leaving = false;
        if (_confirmedVersion is { } version) await _model.PrepareFromAccountAsync(version);
        else await FolderPanel.ActivateAsync();
    }
    protected override void OnDisappearing()
    {
        _model.CancelLoading();
        FolderPanel.Deactivate();
        base.OnDisappearing();
    }

    private async void OnRetryClicked(object? sender, EventArgs e)
    {
        if (_confirmedVersion is { } version) await _model.PrepareFromAccountAsync(version, retry: true);
    }

    private async void OnBackClicked(object? sender, EventArgs e)
    {
        if (_leaving) return;
        _leaving = true;
        try
        {
            if (Navigation.ModalStack.LastOrDefault() == this) await Navigation.PopModalAsync();
            else if (Shell.Current.CurrentPage == this) await Shell.Current.GoToAsync("..");
        }
        finally { _leaving = false; }
    }
}
