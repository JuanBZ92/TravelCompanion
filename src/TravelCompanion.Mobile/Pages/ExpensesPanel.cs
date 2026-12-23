using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using static TravelCompanion.Mobile.Pages.ExpenseUi;

namespace TravelCompanion.Mobile.Pages;

public sealed class ExpensesPanel : ContentView
{
    private readonly ExpenseStore store = MauiProgram.Services.GetRequiredService<ExpenseStore>();
    private readonly AuthSessionService sessions = MauiProgram.Services.GetRequiredService<AuthSessionService>();
    private readonly TravelCompanionApiClient api = MauiProgram.Services.GetRequiredService<TravelCompanionApiClient>();
    private readonly VerticalStackLayout summary = new() { Spacing = 12, Padding = new Thickness(0, 0, 0, 18) };
    private readonly CollectionView list;
    private readonly Label status = Text("", 12);
    private readonly Button add;
    private readonly Button retry;
    private ExpenseBook? book;
    private JournalScope? scope;
    private ExpenseSyncStatus? syncStatus;
    private DateOnly? selectedDate;
    private (Guid? User, Guid? Trip) selectionOwner;
    private IReadOnlyList<DateOnly> dates = [];
    private bool active;
    private bool refreshing;
    private bool opening;
    private bool showingRestrictedActions;
    private string language = ExpenseText.Culture.Name;
    private CatalogAccessWatch? accessWatch;
    private CancellationTokenSource? exporting;
    private int refreshVersion;
    public IReadOnlyList<DateOnly> Dates => scope is { } current && store.IsCurrent(current) ? dates : [];
    public event Action? DatesChanged;

    public void SelectDate(DateOnly? date)
    {
        var owner = (sessions.CurrentUserId, sessions.CurrentTripId);
        if (selectionOwner == owner && selectedDate == date) return;
        selectionOwner = owner;
        selectedDate = date;
        if (active && scope is { } current && store.IsCurrent(current)) Render();
    }

    private void SetDates(IReadOnlyList<DateOnly> value)
    {
        if (dates.SequenceEqual(value)) return;
        dates = value;
        DatesChanged?.Invoke();
    }

    public ExpensesPanel()
    {
        list = new CollectionView { Header = summary, SelectionMode = SelectionMode.None,
            ItemTemplate = new DataTemplate(() =>
            {
                var day = Caption(""); day.SetBinding(Label.TextProperty, nameof(ExpenseRow.Day));
                day.SetBinding(IsVisibleProperty, nameof(ExpenseRow.StartsDay));
                var name = Text("", 19, true); name.SetBinding(Label.TextProperty, nameof(ExpenseRow.Name));
                var detail = Text("", 12); detail.SetBinding(Label.TextProperty, nameof(ExpenseRow.Detail));
                var price = Text("", 18, true); price.SetBinding(Label.TextProperty, nameof(ExpenseRow.Price));
                price.HorizontalTextAlignment = TextAlignment.End; price.LineBreakMode = LineBreakMode.CharacterWrap;
                var icon = new Image { WidthRequest = 24, HeightRequest = 24 };
                icon.BindingContextChanged += (_, _) =>
                {
                    if (icon.BindingContext is ExpenseRow item)
                        icon.SetAppTheme<ImageSource>(Image.SourceProperty, item.Icon.Day, item.Icon.Night);
                };
                icon.SetValue(AutomationProperties.ExcludedWithChildrenProperty, true);
                var row = new Grid { ColumnDefinitions = [new(new GridLength(26)), new(new GridLength(3, GridUnitType.Star)), new(new GridLength(2, GridUnitType.Star))],
                    RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)], ColumnSpacing = 10, RowSpacing = 3, MinimumHeightRequest = 48 };
                row.Add(icon); row.Add(name, 1); row.Add(price, 2); row.Add(detail, 1, 1); Grid.SetColumnSpan(detail, 2);
                var line = new BoxView { HeightRequest = 1 };
                line.SetDynamicResource(BoxView.ColorProperty, "RevLine");
                var layout = new VerticalStackLayout { Spacing = 9, Padding = new Thickness(0, 0, 0, 15), Children = { day, row, line } };
                var open = new Button { BackgroundColor = Colors.Transparent, Padding = 0, MinimumHeightRequest = 48 };
                open.SetBinding(SemanticProperties.DescriptionProperty, nameof(ExpenseRow.OpenDescription));
                open.Clicked += async (_, _) =>
                {
                    if (layout.BindingContext is ExpenseRow item)
                        await Act(async () => await OpenAsync(item.Entry));
                };
                row.Add(open, 0); Grid.SetColumnSpan(open, 3); Grid.SetRowSpan(open, 2);
                return layout;
            }) };
        var refresh = new RefreshView { Content = list };
        refresh.Refreshing += async (_, _) => { try { await RefreshAsync(); } finally { refresh.IsRefreshing = false; } };
        add = Button(ExpenseText.Add, () => OpenAsync(null), true);
        add.IsVisible = false;
        retry = Button(ExpenseText.Retry, RefreshAsync);
        retry.IsVisible = false;
        var feedback = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        status.VerticalOptions = LayoutOptions.Center;
        feedback.Add(status); feedback.Add(retry, 1);
        var root = new Grid { Padding = new Thickness(24, 8, 24, 12), RowSpacing = 6,
            RowDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)] };
        root.Add(refresh); root.Add(feedback, 0, 1); root.Add(add, 0, 2); Content = root;
    }
    internal void RefreshLabels()
    {
        language = ExpenseText.Culture.Name;
        add.Text = ExpenseText.Add;
        retry.Text = ExpenseText.Retry;
        if (!active) return;
        if (!sessions.HasSession || !sessions.CurrentTripId.HasValue) ShowNoTrip();
        else if (book is not null) Render();
        else if (refreshing) status.Text = T("Cargando gastos…", "Loading expenses…");
        else if (retry.IsVisible) ShowError();
    }

    public async Task ActivateAsync()
    {
        if (!active)
        {
            active = true; store.Changed += OnChanged; sessions.StateChanged += OnSessionChanged;
            if (Shell.Current.CurrentPage is ContentPage page)
            {
                accessWatch = new CatalogAccessWatch(page, CheckExpiry);
                accessWatch.Start();
            }
        }
        if (scope is { } previous && !store.IsCurrent(previous)) ClearLocalContent();
        if (language != ExpenseText.Culture.Name) RefreshLabels();
        if (refreshing) return;
        var context = sessions.ContextVersion;
        await RefreshAsync();
        if (!active || context != sessions.ContextVersion) return;
        var pending = MauiProgram.Services.GetRequiredService<PendingExpenseAction>();
        await Act(async () =>
        {
            var current = scope;
            var action = await pending.TakeAsync(current, current is { } captured && book is not null && store.CanUsePremiumOffline(captured, book), () =>
                MauiProgram.Services.GetRequiredService<OfflineSyncCoordinator>().RefreshSettingsAsync());
            if (action is not null && current == scope && active) await PremiumAsync(action);
        });
    }
    public void Deactivate()
    {
        accessWatch?.Stop(); accessWatch = null;
        exporting?.Cancel();
        active = false; store.Changed -= OnChanged; sessions.StateChanged -= OnSessionChanged;
        refreshVersion++; refreshing = false;
    }
    private void CheckExpiry()
    {
        if (!active || !showingRestrictedActions || sessions.HasKnownValidAccess) return;
        exporting?.Cancel();
        Render();
    }
    private void ClearLocalContent()
    {
        scope = null; book = null; syncStatus = null; summary.Clear(); list.ItemsSource = null; status.Text = "";
        showingRestrictedActions = add.IsVisible = retry.IsVisible = false;
        SetDates([]);
    }
    private void OnSessionChanged(object? sender, EventArgs args)
    {
        if (!active) return;
        Dispatcher.Dispatch(() =>
        {
            if (!active) return;
            if (scope is { } latest && store.IsCurrent(latest))
            {
                if (!TripExtras.For(sessions).ExpensesCsv || book is null || !store.CanUsePremiumOffline(latest, book)) exporting?.Cancel();
                Render();
                return;
            }
            exporting?.Cancel();
            refreshVersion++; refreshing = false;
            ClearLocalContent();
            _ = Act(RefreshAsync);
        });
    }
    private async void OnChanged(object? sender, EventArgs args)
    {
        if (!active) return;
        await Act(async () => await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            if (scope is not { } current || !store.IsCurrent(current)) return;
            var latest = await store.ReadAsync(current);
            if (!active || scope != current || !store.IsCurrent(current)) return;
            book = latest;
            Render();
        }));
    }
    private async Task Act(Func<Task> action)
    {
        var operationVersion = refreshVersion;
        var operationScope = scope;
        try { await action(); }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            ClientDiagnostics.Record("expenses_ui_failed", exception: error);
            if (active && operationVersion == refreshVersion && operationScope == scope
                && (operationScope is null || store.IsCurrent(operationScope.Value)))
                ShowError();
        }
    }
    private void ShowError()
    {
        status.Text = T("No pudimos actualizar. Tus gastos guardados siguen disponibles.", "Could not refresh. Saved expenses are still available.");
        retry.IsVisible = true;
    }
    private void ShowNoTrip()
    {
        ClearLocalContent();
        summary.Add(Text(T("Gastos", "Expenses"), 34, true));
        summary.Add(Text(T("Creá un viaje para empezar a registrar tus gastos.", "Create a trip to start tracking expenses.")));
        summary.Add(Button(T("Crear mi viaje", "Create my trip"), BuilderSetupNavigation.OpenAsync, true));
    }
    public async Task RefreshAsync()
    {
        if (refreshing || !active) return;
        refreshing = true;
        var version = ++refreshVersion;
        JournalScope? loadingScope = null;
        bool IsCurrentLoad() => active && version == refreshVersion && loadingScope is { } current
            && scope == current && store.IsCurrent(current);
        try
        {
            if (!sessions.HasSession || !sessions.CurrentTripId.HasValue)
            {
                ShowNoTrip();
                return;
            }
            var current = store.Scope(); loadingScope = current; scope = current;
            if (selectionOwner != (current.UserId, current.TripId)) selectedDate = null;
            retry.IsVisible = false;
            syncStatus = null;
            status.Text = T("Cargando gastos…", "Loading expenses…");
            var local = await store.ReadAsync(current);
            if (!IsCurrentLoad()) return;
            book = local; Render();
            var result = await store.SynchronizeAsync(current);
            if (!IsCurrentLoad()) return;
            syncStatus = result;
            if (result is ExpenseSyncStatus.Synced or ExpenseSyncStatus.LocalOnly)
                await store.InitializeCurrencyAsync(current);
            local = await store.ReadAsync(current);
            if (!IsCurrentLoad()) return;
            book = local;
            Render();
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            ClientDiagnostics.Record("expenses_load_failed", exception: error);
            if (IsCurrentLoad()) ShowError();
        }
        finally { if (version == refreshVersion) refreshing = false; }
    }
    private static Label Caption(string text)
    {
        var label = new Label { Text = text };
        label.SetDynamicResource(StyleProperty, "RevLabel");
        return label;
    }

    private static ProgressBar Bar(decimal value, decimal maximum)
    {
        var bar = new ProgressBar { HeightRequest = 4,
            Progress = maximum > 0 ? (double)Math.Clamp(value / maximum, 0, 1) : 0 };
        bar.SetDynamicResource(ProgressBar.ProgressColorProperty, "RevAccent");
        bar.SetDynamicResource(BackgroundColorProperty, "RevSoft");
        return bar;
    }

    private void Render()
    {
        if (!active || book is null || scope is not { } current || !store.IsCurrent(current)) return;
        var settings = ExpenseSummary.Effective(book).Settings;
        var canBreakDown = store.CanUsePremiumOffline(current, book);
        var data = ExpenseSummary.Build(book, current.TripId, selectedDate, canBreakDown);
        summary.Clear();
        var header = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
        var title = Caption(ExpenseText.Total(selectedDate.HasValue));
        title.VerticalOptions = LayoutOptions.Center;
        header.Add(title);
        var actions = new HorizontalStackLayout { Spacing = 2 };
        actions.Add(IconButton(ExpenseIcon.Adjust, T("Moneda y presupuesto", "Currency and budget"), BudgetAsync));
        var canExport = TripExtras.For(sessions).ExpensesCsv && data.Dates.Count > 0;
        showingRestrictedActions = canBreakDown || canExport;
        if (canExport)
            actions.Add(IconButton(ExpenseIcon.Download, T("Exportar el viaje a CSV", "Export trip to CSV"), () => PremiumAsync("export")));
        header.Add(actions, 1);
        summary.Add(header);
        var total = new Label { Text = (data.PendingConversions > 0 ? "≈ " : "") + ExpenseText.Amount(data.Total, settings.Currency) };
        total.SetDynamicResource(StyleProperty, "RevNumber");
        total.FontSize = total.Text.Length > 10 ? 40 : 54;
        total.LineBreakMode = LineBreakMode.CharacterWrap;
        summary.Add(total);
        if (data.PendingConversions > 0)
            summary.Add(Text(T($"Total parcial · {data.PendingConversions} sin conversión",
                $"Partial total · {data.PendingConversions} awaiting conversion"), 13));
        if (selectedDate.HasValue)
        {
            var trip = ExpenseText.Amount(data.TripTotal, settings.Currency);
            var partial = data.PendingTripConversions > 0 ? T(" · parcial", " · partial") : "";
            summary.Add(Text(T($"Viaje completo · {trip}{partial}", $"Full trip · {trip}{partial}"), 14));
        }
        if (settings.Budget is > 0 and { } budget)
        {
            summary.Add(Bar(data.TripTotal, budget));
            var amount = Money(Math.Abs(budget - data.TripTotal), settings.Currency);
            summary.Add(Text(data.TripTotal <= budget
                ? T($"Quedan {amount} para el viaje", $"{amount} left for the trip")
                : T($"Superaste el presupuesto en {amount}", $"Over budget by {amount}"), 13));
        }
        if (data.Breakdown is { Categories.Count: > 0 } breakdown)
            AddCategories(breakdown, data.Total);
        if (data.Rows.Any(x => !x.Value.Deleted))
            summary.Add(Button(canBreakDown ? T("Ver detalle de gastos", "View spending details")
                : T("Ver desglose con el Pase", "See breakdown with a Pass"), () => PremiumAsync("breakdown")));
        if (book.SettingsConflict)
            summary.Add(Button(T("Revisar cambios del presupuesto", "Review budget conflict"), ResolveBudgetAsync));
        if (data.Rows.Count == 0)
        {
            summary.Add(Text(selectedDate.HasValue ? T("Sin gastos este día", "No expenses this day")
                : T("Todavía no hay gastos", "No expenses yet"), 23, true));
            summary.Add(Text(T("Agregá un gasto para seguir el presupuesto de tu viaje.", "Add an expense to track your trip budget.")));
        }
        DateOnly? previous = null;
        list.ItemsSource = data.Rows.Select(entry =>
        {
            var value = ExpenseSummary.InCurrency(entry.Value, settings.Currency);
            var day = previous != value.Date ? ExpenseText.Day(value.Date) : "";
            previous = value.Date;
            var detail = entry.Conflict ? T("Hay otra versión · revisar", "Another version exists · review")
                : entry.NeedsEdit ? T("Revisá el gasto o su actividad para sincronizar", "Review expense or linked activity to sync")
                : value.Rate is null || value.BaseCurrency != settings.Currency ? T("Conversión pendiente", "Conversion pending")
                : value.Currency == settings.Currency ? Category(value.Category)
                : $"≈ {Money(ExpensePolicy.Converted(value)!.Value, settings.Currency)} · {value.RateDate?.ToString("d", ExpenseText.Culture)}";
            if (!sessions.IsFreeMapPreview && entry.Pending is not null && !entry.Conflict && !entry.NeedsEdit)
                detail += T(" · Sin sincronizar", " · Not synced");
            return new ExpenseRow(entry, day, value.Concept, ExpenseText.Amount(value.Amount, value.Currency), ExpenseIcon.Category(value.Category), detail);
        }).ToArray();
        add.IsVisible = true;
        retry.IsVisible = syncStatus is ExpenseSyncStatus.Offline or ExpenseSyncStatus.Denied or ExpenseSyncStatus.Busy;
        status.Text = syncStatus switch
        {
            ExpenseSyncStatus.Offline => T("No pudimos sincronizar. Mostramos los gastos guardados.", "Unable to sync. Showing saved expenses."),
            ExpenseSyncStatus.Denied => T("Revisá el acceso al viaje para sincronizar.", "Check trip access to sync."),
            ExpenseSyncStatus.Busy => T("Hay una sincronización en curso.", "A sync is in progress."),
            _ when sessions.IsFreeMapPreview => T("Los gastos se guardan solo en este dispositivo.", "Expenses are saved only on this device."),
            null => T("Actualizando gastos…", "Updating expenses…"),
            _ when book.Items.Any(x => x.Pending is not null) || book.PendingSettings is not null =>
                T("Guardado en este dispositivo · pendiente de sincronizar", "Saved on this device · pending sync"),
            _ => ""
        };
        SetDates(data.Dates);
    }

    private void AddCategories(ExpenseBreakdownDto data, decimal total)
    {
        summary.Add(Caption(T("Por categoría", "By category")));
        foreach (var category in data.Categories.OrderByDescending(x => x.Total).ThenBy(x => x.Category))
        {
            var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 8 };
            row.Add(Text(Category(category.Category), 15));
            var value = Text((category.Pending > 0 ? "≈ " : "") + ExpenseText.Amount(category.Total, data.Currency), 15);
            value.HorizontalTextAlignment = TextAlignment.End;
            row.Add(value, 1);
            summary.Add(new VerticalStackLayout { Spacing = 4, Children = { row, Bar(category.Total, total) } });
        }
    }
    private async Task OpenAsync(LocalExpense? entry)
    {
        if (!active || scope is not { } current || book is null || !store.IsCurrent(current)) return;
        if (opening || entry is not null && (entry.Value.TripId != current.TripId || !book.Items.Contains(entry))) return;
        opening = true;
        try { await OpenEntryAsync(current, entry); }
        finally { opening = false; }
    }

    private async Task OpenEntryAsync(JournalScope current, LocalExpense? entry)
    {
        if (entry?.Conflict == true)
        {
            var local = $"{entry.Value.Concept}: {Money(entry.Value.Amount, entry.Value.Currency)}";
            var remote = entry.Server is { } server ? $"{server.Concept}: {Money(server.Amount, server.Currency)}{(server.Deleted ? T(" · eliminado", " · deleted") : "")}" : T("Sin registro remoto", "No remote record");
            var choice = await Shell.Current.DisplayActionSheetAsync($"{T("Este dispositivo", "This device")}: {local}\n{T("Servidor", "Server")}: {remote}", T("Cancelar", "Cancel"), null,
                T("Mantener mi versión", "Keep my version"), T("Usar versión del servidor", "Use server version"));
            if (choice == T("Mantener mi versión", "Keep my version") || choice == T("Usar versión del servidor", "Use server version"))
            { await store.ResolveAsync(current, entry.Value.Id, choice == T("Mantener mi versión", "Keep my version")); await RefreshAsync(); }
            return;
        }
        await Shell.Current.Navigation.PushModalAsync(new ExpenseEditorPage(current, book!, entry?.Value, selectedDate: selectedDate));
    }
    private async Task ResolveBudgetAsync()
    {
        if (!active || scope is not { } current || !store.IsCurrent(current) || book?.PendingSettings is not { } pending) return;
        var choice = await Shell.Current.DisplayActionSheetAsync($"{pending.Budget} {pending.Currency} / {book.Settings.Budget} {book.Settings.Currency}", T("Cancelar", "Cancel"), null,
            T("Mantener mi versión", "Keep my version"), T("Usar versión del servidor", "Use server version"));
        if (choice == T("Mantener mi versión", "Keep my version") || choice == T("Usar versión del servidor", "Use server version"))
        { await store.ResolveSettingsAsync(current, choice == T("Mantener mi versión", "Keep my version")); await RefreshAsync(); }
    }
    private async Task BudgetAsync()
    {
        if (!active || book is null || scope is not { } current || !store.IsCurrent(current)) return;
        var effective = ExpenseSummary.Effective(book);
        await Shell.Current.Navigation.PushModalAsync(new ExpenseBudgetPage(effective.Settings, async (currency, budget) =>
        {
            await store.SaveBudgetAsync(current, effective.Settings, currency, budget);
            _ = SyncAfterLocalSaveAsync(current);
        }));
    }
    private async Task PremiumAsync(string action)
    {
        if (!active || scope is not { } current || book is null || !store.IsCurrent(current)) return;
        if (action == "export" && (!TripExtras.For(sessions).ExpensesCsv || exporting is not null)) return;
        if (!store.CanUsePremiumOffline(current, book))
        {
            MauiProgram.Services.GetRequiredService<PendingExpenseAction>().Remember(current, action);
            await PaywallNavigation.OpenAsync(PaywallEntryPoint.Expenses); return;
        }
        if (action == "breakdown")
        {
            var local = book;
            var data = ExpenseSummary.Build(local, current.TripId, selectedDate, showBreakdown: true);
            await Shell.Current.Navigation.PushModalAsync(new ExpenseBreakdownPage(data.Breakdown!,
                data.Rows.Any(x => x.Pending is not null) || local.PendingSettings is not null,
                () => store.CanUsePremiumOffline(current, local)));
            return;
        }
        if (book.Items.Any(x => x.Pending is not null) || book.PendingSettings is not null)
            throw new InvalidOperationException(T("Sincronizá los gastos pendientes antes de exportar.", "Sync pending expenses before exporting."));
        var token = await sessions.GetTokenAsync();
        if (!active || !store.IsCurrent(current)) return;
        if (token is null) throw new InvalidOperationException(T("Sesión no disponible.", "Session unavailable."));
        try
        {
            if (action == "export" && exporting is null && TripExtras.For(sessions).ExpensesCsv
                && book is not null && store.CanUsePremiumOffline(current, book))
            {
                using var operation = exporting = new CancellationTokenSource();
                try
                {
                    var bytes = await api.ExportExpensesAsync(token, current.TripId, operation.Token);
                    await ExpenseCsvExport.ShareAsync(bytes, () => active && !operation.IsCancellationRequested
                        && TripExtras.For(sessions).ExpensesCsv && book is not null && store.IsCurrent(current)
                        && store.CanUsePremiumOffline(current, book),
                        path => Share.Default.RequestAsync(new ShareFileRequest(T("Gastos del viaje", "Trip expenses"), new ShareFile(path))));
                }
                catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
                finally { exporting = null; }
            }
        }
        catch (HttpRequestException error) when (error.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized)
        {
            store.DenyPremium(current);
            if (!active || !store.IsCurrent(current) || book is null) return;
            book = book with { HasPremium = false };
            Render();
            if (error.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                throw new InvalidOperationException(T("Sesión no disponible.", "Session unavailable."));
            await PremiumAsync(action);
        }
    }
    private async Task SyncAfterLocalSaveAsync(JournalScope current)
    {
        try { await store.SyncAsync(current); }
        catch (OperationCanceledException) { }
        catch (Exception error) { ClientDiagnostics.Record("expenses_background_sync_failed", exception: error); }
    }
    private sealed record ExpenseRow(LocalExpense Entry, string Day, string Name, string Price, ExpenseIcon Icon, string Detail)
    {
        public bool StartsDay => Day.Length != 0;
        public string OpenDescription => $"{Name}. {Price}. {Detail}. {T("Editar gasto", "Edit expense")}";
    }
}

internal sealed class ExpenseBudgetPage : TripScopedPage
{
    private bool saving;
    protected override bool OnBackButtonPressed() => saving || base.OnBackButtonPressed();
    public ExpenseBudgetPage(ExpenseSettingsDto current, Func<string, decimal?, Task> save)
    {
        SetDynamicResource(BackgroundColorProperty, "RevBase");
        SafeAreaEdges = SafeAreaEdges.All;
        var currency = new Picker { ItemsSource = ExpensePolicy.Currencies, SelectedItem = current.Currency, Title = T("Moneda del resumen", "Summary currency") };
        var budget = new Entry { Keyboard = Keyboard.Numeric, Placeholder = T("Sin presupuesto", "No budget"), Text = current.Budget?.ToString(ExpenseText.Culture) };
        StyleCurrency(currency);
        JournalUi.StyleInput(budget);
        Content = new ScrollView { Content = new VerticalStackLayout { Padding = 24, Spacing = 20, Children =
        {
            Button(T("Cerrar", "Close"), () => saving ? Task.CompletedTask : Navigation.PopModalAsync()), Text(T("Moneda y presupuesto", "Currency and budget"), 28, true), currency, budget,
            Text(T("Opcional. Si cambiás de moneda, confirmá el presupuesto en la nueva moneda.", "Optional. When changing currency, confirm your budget in the new currency.")),
            Button(T("Guardar", "Save"), async () =>
            {
                decimal? value = null;
                if (!string.IsNullOrWhiteSpace(budget.Text))
                { if (!ExpensePolicy.TryAmount(budget.Text, out var parsed)) throw new ArgumentException(T("Presupuesto no válido.", "Invalid budget.")); value = parsed; }
                var code = currency.SelectedItem as string ?? current.Currency;
                if (value.HasValue && ExpensePolicy.Round(value.Value, code) != value) throw new ArgumentException(T("Revisá los decimales.", "Check decimal places."));
                if (code != current.Currency && !await DisplayAlertAsync(T("Cambiar moneda", "Change currency"), T("Se recalcularán los gastos y se reemplazará el presupuesto con el importe ingresado.", "Expenses will be converted and the budget replaced with the amount entered."), T("Confirmar", "Confirm"), T("Cancelar", "Cancel"))) return;
                saving = true;
                try { await save(code, value); if (Navigation.ModalStack.LastOrDefault() == this) await Navigation.PopModalAsync(); }
                finally { saving = false; }
            }, true)
        } } };
    }
}
