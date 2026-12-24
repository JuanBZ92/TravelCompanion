using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Pages;

public partial class JournalPage : ContentPage, IQueryAttributable
{
    private readonly JournalViewModel _viewModel;
    private readonly JournalStore _store;
    private readonly AuthSessionService _sessions = MauiProgram.Services.GetRequiredService<AuthSessionService>();
    private CancellationTokenSource? _section;
    private JournalOpenRequest? _request;
    private bool _visible;
    private bool _choosingDay;
    private bool _openingSearch;
    private async void OnSearchClicked(object? sender, EventArgs e)
    {
        if (_openingSearch || !_viewModel.JournalEnabled || !_viewModel.HasTrip || !_viewModel.SectionIsCurrent) return;
        var context = _sessions.ContextVersion;
        _openingSearch = true;
        try { await Navigation.PushModalAsync(new TripSearchPage(Services.TripSearchKind.Memory)); }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            Services.ClientDiagnostics.Record("journal_search_open_failed", exception: error);
            if (_sessions.ContextVersion == context && _sessions.HasSession)
                await DisplayAlertAsync("YUKU", Services.LocalizationResourceManager.Instance["UxActionFailed"], "OK");
        }
        finally { _openingSearch = false; }
    }
    public JournalPage()
    {
        InitializeComponent();
        BindingContext = _viewModel = MauiProgram.Services.GetRequiredService<JournalViewModel>();
        _store = MauiProgram.Services.GetRequiredService<JournalStore>();
        Expenses.DatesChanged += () =>
        {
            if (_visible && _viewModel.ShowingExpenses) _viewModel.SetExpenseDates(Expenses.Dates);
        };
        SizeChanged += (_, _) =>
        {
            var wide = _viewModel.JournalEnabled && Width >= 650 && Height < 480;
            Grid.SetColumnSpan(TitleBar, wide ? 1 : 2);
            Grid.SetColumnSpan(Sections, wide ? 1 : 2);
            Grid.SetColumn(Sections, wide ? 1 : 0);
            Grid.SetRow(Sections, wide ? 0 : 1);
        };
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (JournalOpenRequest.From(query) is not { } target) return;
        _request = target;
        if (_visible) Dispatcher.Dispatch(async () =>
        {
            if (_visible && _request.HasValue) await OpenRequestedAsync();
        });
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _visible = true;
        LocalizationResourceManager.Instance.CultureChanged -= OnCultureChanged;
        LocalizationResourceManager.Instance.CultureChanged += OnCultureChanged;
        _sessions.StateChanged -= OnSessionChanged;
        _sessions.StateChanged += OnSessionChanged;
        await OpenRequestedAsync();
    }

    protected override void OnDisappearing()
    {
        _visible = false;
        LocalizationResourceManager.Instance.CultureChanged -= OnCultureChanged;
        _sessions.StateChanged -= OnSessionChanged;
        StopSection();
        base.OnDisappearing();
    }

    private void OnCultureChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(() =>
    {
        if (!_visible || !_viewModel.SectionIsCurrent) return;
        _viewModel.RefreshLabels();
        if (_viewModel.ShowingExpenses) Expenses.RefreshLabels();
    });

    private void StopSection()
    {
        _store.SynchronizationChanged -= OnSynchronizationChanged;
        _section?.Cancel();
        _section?.Dispose();
        _section = null;
        Expenses.Deactivate();
        _viewModel.CancelLoading();
    }

    private Task OpenRequestedAsync()
    {
        var target = _request;
        _request = null;
        return OpenSectionAsync(target?.Expenses ?? _viewModel.ShowingExpenses, target?.Date);
    }

    private async void OnNotesClicked(object? sender, EventArgs e)
    {
        if (_viewModel.ShowingExpenses) await OpenSectionAsync(false);
    }

    private async void OnExpensesClicked(object? sender, EventArgs e)
    {
        if (_viewModel.ShowingNotes) await OpenSectionAsync(true);
    }

    private async Task OpenSectionAsync(bool expenses, DateOnly? date = null)
    {
        if (!_visible) return;
        StopSection();
        _section = new();
        var ct = _section.Token;
        expenses |= !_viewModel.JournalEnabled;
        _viewModel.SelectSection(expenses, date);
        try
        {
            if (expenses)
            {
                Expenses.SelectDate(_viewModel.SelectedDate);
                await Task.WhenAll(Expenses.ActivateAsync(), _viewModel.LoadExpenseDatesAsync(ct));
                if (!ct.IsCancellationRequested) _viewModel.SetExpenseDates(Expenses.Dates);
            }
            else
            {
                _store.SynchronizationChanged += OnSynchronizationChanged;
                await _viewModel.LoadAsync();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            ClientDiagnostics.Record("journal_section_failed", exception: ex);
            if (!ct.IsCancellationRequested)
                await DisplayAlertAsync(_viewModel.Heading, JournalText.Get("UxActionFailed"), JournalText.Get("JournalOk"));
        }
    }

    private void OnSessionChanged(object? sender, EventArgs e) => Dispatcher.Dispatch(async () =>
    {
        if (!_visible) return;
        if (!_viewModel.SectionIsCurrent || (!_viewModel.JournalEnabled && _viewModel.ShowingNotes))
            await OpenSectionAsync(_viewModel.ShowingExpenses);
        else _viewModel.RefreshActions();
    });

    private async void OnChooseDay(object? sender, EventArgs e)
    {
        if (_choosingDay || !_viewModel.HasDates || _section is null) return;
        _choosingDay = true;
        var ct = _section.Token;
        try
        {
            var dates = _viewModel.Dates;
            var names = dates.Select(day => day.ToString("D", JournalText.Culture)).Prepend(JournalText.Get("RevDiaryAllDays")).ToArray();
            var answer = await DisplayActionSheetAsync(JournalText.Get("RevDiaryDate"), JournalText.Get("CommonCancel"), null, names);
            var index = Array.IndexOf(names, answer);
            if (index < 0 || ct.IsCancellationRequested || !_viewModel.SectionIsCurrent) return;
            _viewModel.SelectDate(index == 0 ? null : dates[index - 1]);
            if (_viewModel.ShowingExpenses) Expenses.SelectDate(_viewModel.SelectedDate);
            else if (_viewModel.Days.Count > 0) JournalList.ScrollTo(0, position: ScrollToPosition.Start, animate: false);
        }
        catch (OperationCanceledException) { }
        finally { _choosingDay = false; }
    }

    private void OnSynchronizationChanged(object? sender, JournalScope scope)
    {
        if (!_store.IsCurrent(scope) || _store.GetSynchronizationState(scope) == JournalSynchronizationState.Synchronizing) return;
        Dispatcher.Dispatch(async () =>
        {
            if (_viewModel.ShowingExpenses || _section is not { } observation || observation.IsCancellationRequested) return;
            var ct = observation.Token;
            try
            {
                if (!ct.IsCancellationRequested && _store.IsCurrent(scope))
                    await _viewModel.RefreshLocalSynchronizationAsync(scope, ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { ClientDiagnostics.Record("journal_sync_refresh_failed", exception: error); }
        });
    }
    private void OnJournalScrolled(object? sender, ItemsViewScrolledEventArgs e) =>
        _viewModel.SetVisibleRange(e.FirstVisibleItemIndex, e.LastVisibleItemIndex);
}
