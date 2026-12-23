using System.ComponentModel;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Pages;

[QueryProperty(nameof(EntryPoint), "EntryPoint")]
public partial class PaywallPage : ContentPage
{
    private readonly PaywallViewModel _viewModel;
    private bool _isVisible;
    private CancellationTokenSource? _load;
    public string? EntryPoint { set => _viewModel.SetEntryPoint(value); }
    public PaywallPage()
        : this(MauiProgram.Services.GetRequiredService<PaywallViewModel>())
    {
    }

    public PaywallPage(PaywallViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _isVisible = true;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _load?.Cancel();
        _load?.Dispose();
        _load = new();
        await Task.WhenAll(LoadCountsAsync(_load.Token), _viewModel.LoadOfferCommand.ExecuteAsync(null));
    }

    protected override void OnDisappearing()
    {
        _isVisible = false;
        _load?.Cancel();
        _load?.Dispose();
        _load = null;
        BindableLayout.SetItemsSource(Counts, null);
        _viewModel.Leave();
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnDisappearing();
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (height > 0) Cover.HeightRequest = Math.Clamp(height * .51, 230, 480);
    }

    private async void OnRetryCounts(object? sender, EventArgs e)
    {
        if (_load is not null) await LoadCountsAsync(_load.Token);
    }

    private async Task LoadCountsAsync(CancellationToken ct)
    {
        RetryCounts.IsVisible = false;
        var session = MauiProgram.Services.GetRequiredService<AuthSessionService>();
        var context = session.ContextVersion;
        bool Current() => !ct.IsCancellationRequested && session.HasSession &&
            session.HasKnownValidAccess && session.ContextVersion == context;
        void Show(IEnumerable<ExploreCity> cities)
        {
            if (Current()) BindableLayout.SetItemsSource(Counts, cities
                .Where(c => c.Count.HasValue).ToArray());
        }
        try
        {
            if (session.IsFreeMapPreview)
            {
                var store = MauiProgram.Services.GetRequiredService<FreeMapStore>();
                var cached = await store.GetCachedCitiesAsync(ct);
                if (cached != null) Show(cached.Value.Select(c => new ExploreCity(c.Slug, c.Name, c.PlaceCount)));
                if (await session.GetTokenAsync() is { Length: > 0 } token && Current()
                    && await store.RefreshCitiesAsync(token, ct) is { } cities)
                    Show(cities.Select(c => new ExploreCity(c.Slug, c.Name, c.PlaceCount)));
            }
            else
            {
                var store = MauiProgram.Services.GetRequiredService<MobileBootstrapStore>();
                var catalog = (await store.GetCachedAsync(cancellationToken: ct))?.Value;
                if (catalog == null && await session.GetTokenAsync() is { Length: > 0 } token && Current())
                    catalog = await store.RefreshAsync(token, cancellationToken: ct);
                if (catalog != null && Current())
                    Show(ExploreCatalog.Cities(CatalogAccess.Project(session, catalog, DateTimeOffset.UtcNow).Recommendations));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { ClientDiagnostics.Record("pass_counts_failed", exception: ex); }
        if (!ct.IsCancellationRequested)
            RetryCounts.IsVisible = Counts.Children.Count == 0;
    }

    private async void OnBackClicked(object? sender, EventArgs e)
    {
        if (!_isVisible || Shell.Current.CurrentPage != this) return;
        try { await Shell.Current.GoToAsync(".."); }
        catch (Exception ex) { ClientDiagnostics.Record("paywall_back_failed", exception: ex); }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PaywallViewModel.IsEnteringPin) && _viewModel.IsEnteringPin)
            Dispatcher.Dispatch(() =>
            {
                if (_isVisible && _viewModel.IsEnteringPin) PinInput.Focus();
            });
        if (e.PropertyName == nameof(PaywallViewModel.IsBusy) && !_viewModel.IsBusy)
            Dispatcher.Dispatch(() => _ = RevealFeedbackAsync());
    }

    private async Task RevealFeedbackAsync()
    {
        if (!_isVisible || _viewModel.IsBusy) return;
        var message = _viewModel.HasError ? _viewModel.ErrorMessage : _viewModel.StateText;
        if (string.IsNullOrWhiteSpace(message)) return;
        try
        {
            await PassScroll.ScrollToAsync(_viewModel.HasError ? PassError : PassState,
                ScrollToPosition.MakeVisible, animated: false);
            if (_isVisible && !_viewModel.IsBusy)
                SemanticScreenReader.Default.Announce(message);
        }
        catch (Exception ex)
        {
            ClientDiagnostics.Record("paywall_feedback_failed", exception: ex);
        }
    }
}
