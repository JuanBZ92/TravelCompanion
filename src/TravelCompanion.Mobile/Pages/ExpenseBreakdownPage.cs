using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;
using static TravelCompanion.Mobile.Pages.ExpenseUi;

namespace TravelCompanion.Mobile.Pages;

public sealed class ExpenseBreakdownPage : TripScopedPage
{
    private readonly ExpenseStore store;
    private readonly Func<bool> canView;
    private CatalogAccessWatch? accessWatch;

    internal sealed record Group(string Label, decimal Amount, int Pending, int Index);

    internal static IEnumerable<Group> Groups(ExpenseBreakdownDto data, bool byDay) => byDay
        ? data.Days.Select((day, i) => new Group(day.Date.ToString("d MMMM"), day.Total, day.Pending, i))
        : data.Categories.OrderByDescending(item => item.Total)
            .Select((item, i) => new Group(Category(item.Category), item.Total, item.Pending, i));

    // The inline summary and the virtualized full list share the same scale and rows.
    internal static View Row(string currency, decimal total, Group? group = null)
    {
        var label = Text("", 16);
        label.TextColor = Ink;
        var amount = Text("");
        amount.FontFamily = "OpenSansSemibold";
        amount.TextColor = Ink;
        amount.HorizontalTextAlignment = TextAlignment.End;
        var values = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 10 };
        values.Add(label);
        values.Add(amount, 1);
        var bar = new ProgressBar { HeightRequest = 4, BackgroundColor = EditorialUi.Selection, InputTransparent = true };
        var row = new VerticalStackLayout
        {
            Spacing = 0, Children =
            {
                new BoxView { Color = EditorialUi.Line, HeightRequest = 1 },
                new VerticalStackLayout { Padding = new Thickness(0, 18), Spacing = 12, Children = { values, bar } }
            }
        };
        void Bind(Group item)
        {
            label.Text = item.Label;
            amount.Text = (item.Pending > 0 ? "≈ " : "") + Money(item.Amount, currency);
            bar.Progress = total > 0 ? (double)Math.Clamp(item.Amount / total, 0, 1) : 0;
            bar.ProgressColor = (item.Index % 4) switch
            {
                1 => Color.FromArgb("#A57D52"),
                2 => Color.FromArgb("#777C5D"),
                3 => Color.FromArgb("#AD806D"),
                _ => EditorialUi.Accent
            };
        }
        if (group is not null) Bind(group);
        else row.BindingContextChanged += (_, _) => { if (row.BindingContext is Group item) Bind(item); };
        return row;
    }

    internal ExpenseBreakdownPage(ExpenseStore store, Func<bool> canView, ExpenseBreakdownDto data, bool byDay, bool pendingSync)
    {
        this.store = store;
        this.canView = canView;
        BackgroundColor = Paper;
        SafeAreaEdges = SafeAreaEdges.All;
        var heading = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        heading.Add(EditorialUi.Heading(GroupTitle(byDay)));
        heading.Add(EditorialUi.Icon("kyoto_close.png", T("Cerrar", "Close"), () => Navigation.PopModalAsync()), 1);
        var header = new VerticalStackLayout { Spacing = 12, Padding = new Thickness(0, 8, 0, 20) };
        if (pendingSync) header.Add(Text(T("Incluye gastos pendientes de sincronizar.", "Includes expenses pending sync."), 13));
        var missing = data.Categories.Sum(x => x.Pending);
        if (missing > 0) header.Add(Text(T($"Total parcial · {missing} sin conversión", $"Partial total · {missing} awaiting conversion"), 13));
        var total = data.Categories.Sum(x => x.Total);
        header.Add(Text(Money(total, data.Currency), 30, true));
        var list = new CollectionView
        {
            Header = header, ItemsSource = Groups(data, byDay).ToArray(), SelectionMode = SelectionMode.None,
            ItemTemplate = new DataTemplate(() => Row(data.Currency, total))
        };
        var layout = new Grid { Padding = new Thickness(24, 16), RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)], RowSpacing = 12 };
        layout.Add(heading); layout.Add(list, 0, 1); Content = layout;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        store.Changed += OnBookChanged;
        (accessWatch ??= new(this, OnTripAccessChanged)).Start();
    }

    protected override void OnDisappearing()
    {
        accessWatch?.Stop();
        store.Changed -= OnBookChanged;
        base.OnDisappearing();
    }

    private void OnBookChanged(object? sender, EventArgs args) => Dispatcher.Dispatch(OnTripAccessChanged);

    protected override void OnTripAccessChanged()
    {
        if (Content is null || canView()) return;
        Content = null;
        if (Navigation.ModalStack.LastOrDefault() == this) _ = Navigation.PopModalAsync(false);
    }
}
