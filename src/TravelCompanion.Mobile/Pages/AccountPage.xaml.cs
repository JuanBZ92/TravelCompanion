using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Pages;

public partial class AccountPage : ContentPage
{
    private readonly AccountViewModel _viewModel;
    private readonly AuthSessionService _session = MauiProgram.Services.GetRequiredService<AuthSessionService>();
    private CancellationTokenSource? _refreshSettings;
    private CancellationTokenSource? _visible;

    public AccountPage() : this(MauiProgram.Services.GetRequiredService<AccountViewModel>()) { }

    public AccountPage(AccountViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _visible = new();
        _viewModel.RefreshAccess();
        _viewModel.RefreshLabels();
        _session.StateChanged += OnAccessChanged;
        LocalizationResourceManager.Instance.CultureChanged += OnCultureChanged;
        await Task.WhenAll(RefreshSavedTripAsync(), _viewModel.LoadAccountCommand.ExecuteAsync(null));
    }

    protected override void OnDisappearing()
    {
        _refreshSettings?.Cancel();
        _visible?.Cancel();
        _visible?.Dispose();
        _visible = null;
        _session.StateChanged -= OnAccessChanged;
        RefreshSettingsStatus.IsVisible = false;
        LocalizationResourceManager.Instance.CultureChanged -= OnCultureChanged;
        base.OnDisappearing();
    }

    private void OnAccessChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(async () =>
    {
        if (_visible is null) return;
        _viewModel.RefreshAccess();
        await RefreshSavedTripAsync();
    });

    private void OnCultureChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(async () =>
    {
        if (_visible is null) return;
        _viewModel.RefreshLabels();
        await RefreshSavedTripAsync();
    });

    private Task RefreshSavedTripAsync() => _visible is null ? Task.CompletedTask
        : _viewModel.RefreshSavedTripAsync(MauiProgram.Services.GetRequiredService<MobileBootstrapStore>(),
            MauiProgram.Services.GetRequiredService<OfflineTripPreparationService>(),
            MauiProgram.Services.GetRequiredService<MobileSyncStateStore>(), _visible.Token);

    private async void OnDiagnosticsClicked(object? sender, EventArgs e)
    {
        if (_visible is not null && _session.HasSession) await ClientDiagnostics.ShareAsync(this);
    }

    private async void OnSavedClicked(object? sender, EventArgs e)
    {
        if (_visible is not { } visible || !_viewModel.HasCurrentTrip) return;
        var version = _session.ContextVersion;
        await RefreshSavedTripAsync();
        bool Current() => visible == _visible && version == _session.ContextVersion && _viewModel.HasCurrentTrip;
        if (!Current()) return;
        var text = LocalizationResourceManager.Instance;
        var status = _viewModel.LocalSaveStatus + "\n\n";
        if (!_viewModel.CanPrepareTrip)
        {
            await DisplayAlertAsync(text["RevAccountDevice"], status + text["RevAccountLocalDetail"], text["AssistantClose"]);
            return;
        }
        if (await DisplayAlertAsync(text["RevAccountDevice"], status + text["OfflineScope"],
                text["PreparationDownload"], text["AssistantClose"]) && Current() && _viewModel.CanPrepareTrip)
        {
            var page = MauiProgram.Services.GetRequiredService<TripPreparationPage>();
            page.ShowOfflinePreparation(version);
            await Navigation.PushModalAsync(page);
        }
    }

    private async void OnRefreshSettingsClicked(object? sender, EventArgs e)
    {
        if (_refreshSettings is not null) return;
        using var request = _refreshSettings = new CancellationTokenSource();
        var scope = _session.SyncScope;
        RefreshSettingsButton.IsEnabled = false;
        RefreshSettingsStatus.IsVisible = false;
        RefreshingSettings.IsVisible = RefreshingSettings.IsRunning = true;
        var updated = false;
        try
        {
            updated = await MauiProgram.Services.GetRequiredService<OfflineSyncCoordinator>()
                .RefreshSettingsAsync(request.Token);
            if (updated && !request.IsCancellationRequested && _session.HasSession && _session.SyncScope == scope
                && _viewModel.LoadAccountCommand.CanExecute(null))
                await _viewModel.LoadAccountCommand.ExecuteAsync(null);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { return; }
        catch (Exception error) { ClientDiagnostics.Record("account_refresh_failed", exception: error); }
        finally
        {
            _refreshSettings = null;
            RefreshingSettings.IsVisible = RefreshingSettings.IsRunning = false;
            RefreshSettingsButton.IsEnabled = true;
        }

        if (request.IsCancellationRequested || !_session.HasSession || _session.SyncScope != scope) return;
        var key = updated ? "AccountSettingsUpdated"
            : Connectivity.Current.NetworkAccess != NetworkAccess.Internet ? "AccountSettingsOffline" : "AccountSettingsFailed";
        RefreshSettingsStatus.SetBinding(Label.TextProperty, new Binding($"[{key}]", source: LocalizationResourceManager.Instance));
        RefreshSettingsStatus.IsVisible = true;
    }

}
