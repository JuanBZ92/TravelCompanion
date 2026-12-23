using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Pages;

public partial class LoginPage : ContentPage, IQueryAttributable
{
    private bool _fromTrip;
    private LoginViewModel ViewModel => (LoginViewModel)BindingContext;

    private async void OnDiagnosticsClicked(object? sender, EventArgs e)
    {
        ViewModel.Pin = string.Empty;
        await Services.ClientDiagnostics.ShareAsync(this);
    }

    public LoginPage()
        : this(MauiProgram.Services.GetRequiredService<LoginViewModel>())
    {
    }

    public LoginPage(LoginViewModel viewModel)
    {
        InitializeComponent();
        for (var index = 0; index < PinEntry.MaxLength; index++)
        {
            var dot = new Label
            {
                FontSize = 26, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center
            };
            dot.SetDynamicResource(Label.TextColorProperty, "RevInk");
            AutomationProperties.SetIsInAccessibleTree(dot, false);
            PinSlots.Add(dot, index);
            var line = new BoxView { HeightRequest = 1, VerticalOptions = LayoutOptions.End };
            line.SetDynamicResource(BoxView.ColorProperty, "RevMuted");
            PinSlots.Add(line, index);
        }
        BindingContext = viewModel;
#if ANDROID && INTERNAL_BETA
        var enlarge = !MainActivity.PreviewLargeText;
        var label = EditorialUi.TextResource(enlarge ? "BetaPreviewLargeText" : "BetaRestoreText");
        var preview = EditorialUi.Button(label, () =>
        {
            if (!viewModel.IsBusy && viewModel.Pin.Length == 0 && Platform.CurrentActivity is MainActivity activity)
                activity.SetTextPreview(enlarge);
            return Task.CompletedTask;
        });
        preview.LineBreakMode = LineBreakMode.WordWrap;
        preview.IsVisible = false;
        preview.Triggers.Add(new MultiTrigger(typeof(Button))
        {
            Conditions =
            {
                new BindingCondition { Binding = Binding.Create(static (LoginViewModel vm) => vm.IsBusy), Value = false },
                new BindingCondition { Binding = Binding.Create(static (LoginViewModel vm) => vm.Pin), Value = string.Empty }
            },
            Setters = { new Setter { Property = IsVisibleProperty, Value = true } }
        });
        AccessActions.Add(preview);
#endif
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("OpenPin", out var open) && open is true)
        {
            _fromTrip = true;
            ViewModel.Activate(fromTrip: true);
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        ViewModel.Activate(_fromTrip);
    }

    protected override void OnDisappearing()
    {
        ViewModel.Deactivate();
        base.OnDisappearing();
    }

    protected override bool OnBackButtonPressed()
    {
        if (!ViewModel.IsEnteringPin && !ViewModel.IsBusy) return base.OnBackButtonPressed();
        ViewModel.CancelCommand.Execute(null);
        return true;
    }

    private void OnPinFocusChanged(object? sender, FocusEventArgs e) => Keypad.IsVisible = !e.IsFocused;

    private void OnPinChanged(object? sender, TextChangedEventArgs e)
    {
        var length = e.NewTextValue?.Length ?? 0;
        foreach (var dot in PinSlots.Children.OfType<Label>())
            dot.Text = Grid.GetColumn(dot) < length ? "●" : string.Empty;
    }
}
