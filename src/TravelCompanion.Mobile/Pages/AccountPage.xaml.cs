using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Pages;

public partial class AccountPage : ContentPage
{
    private async void OnDiagnosticsClicked(object? sender, EventArgs e) => await Services.ClientDiagnostics.ShareAsync(this);
    private async void OnDocumentsClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync(nameof(DocsPage));
    private async void OnLogoutClicked(object? sender, EventArgs e)
    {
        if (Shell.Current is AppShell shell)
        {
            CollapseOptions();
            await shell.SignOutAsync();
            _viewModel.PrepareForSession();
        }
    }
    private readonly AccountViewModel _viewModel;
    private string? _menuCulture;

    public AccountPage() : this(MauiProgram.Services.GetRequiredService<AccountViewModel>()) { }

    public AccountPage(AccountViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_viewModel.CanShowAccount)
        {
            CollapseOptions();
            _viewModel.PrepareForSession();
            await AccountScroll.ScrollToAsync(0, 0, false);
        }
        if (!_viewModel.CanShowAccount) return;
        var culture = Services.LocalizationResourceManager.Instance.CurrentCulture.Name;
        if (_menuCulture != culture)
        {
            MenuRow(TripsRow, "kyoto_folder_reservations.png", "AccountTripsTitle", "KyotoAccountTrips", TripOptions);
            MenuRow(PassRow, "kyoto_account_pass.png", "AccountPass", "KyotoAccountPass", null);
            MenuRow(AccessRow, "kyoto_account_access.png", "KyotoAccountAccess", "KyotoAccountRecovery", AccessOptions);
            MenuRow(PrivacyRow, "kyoto_account_info.png", "KyotoAccountPrivacy", "KyotoAccountData", PrivacyOptions);
            _menuCulture = culture;
        }
        await _viewModel.LoadAccountCommand.ExecuteAsync(null);
    }

    private void CollapseOptions()
    {
        TripOptions.IsVisible = AccessOptions.IsVisible = PrivacyOptions.IsVisible = false;
    }

    private void MenuRow(Grid row, string icon, string titleKey, string hintKey, View? options)
    {
        var title = EditorialUi.TextResource(titleKey);
        var hint = EditorialUi.TextResource(hintKey);
        var heading = EditorialUi.Text(title);
        heading.FontFamily = "OpenSansSemibold";
        heading.TextColor = EditorialUi.Ink;
        var content = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection(
                new ColumnDefinition(28), new ColumnDefinition(GridLength.Star), new ColumnDefinition(24)),
            ColumnSpacing = 14, Padding = new Thickness(0, 12), InputTransparent = true, VerticalOptions = LayoutOptions.Center
        };
        content.Add(new Image { Source = icon, HeightRequest = 24, WidthRequest = 24 });
        content.Add(new VerticalStackLayout { Spacing = 4, Children = { heading, EditorialUi.Text(hint, 14) } }, 1);
        var arrow = new Image { Source = "kyoto_more.png", WidthRequest = 18, HeightRequest = 18 };
        content.Add(arrow, 2);
        AutomationProperties.SetExcludedWithChildren(content, true);
        // Keep the entire row keyboard-accessible as a single native button.
        var button = EditorialUi.Button("", async () =>
        {
            if (!_viewModel.CanShowAccount) return;
            if (options is null)
            {
                await Services.PaywallNavigation.OpenAsync(Shared.Dtos.PaywallEntryPoint.Today);
                return;
            }
            var open = !options.IsVisible;
            CollapseOptions();
            options.IsVisible = open;
            if (open) await AccountScroll.ScrollToAsync(row, ScrollToPosition.Start, true);
        });
        if (options is not null)
        {
            var expanded = new DataTrigger(typeof(Image))
            {
                Binding = new Binding(nameof(IsVisible), source: options), Value = true
            };
            expanded.Setters.Add(new Setter { Property = RotationProperty, Value = 90d });
            arrow.Triggers.Add(expanded);
        }
        SemanticProperties.SetDescription(button, title);
        SemanticProperties.SetHint(button, hint);
        row.Children.Clear();
        row.MinimumHeightRequest = 72;
        row.Add(button);
        row.Add(content);
    }
}
