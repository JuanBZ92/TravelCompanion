using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Pages;

public partial class LoginPage : ContentPage
{
    private async void OnDiagnosticsClicked(object? sender, EventArgs e) => await Services.ClientDiagnostics.ShareAsync(this);
    public LoginPage()
        : this(MauiProgram.Services.GetRequiredService<LoginViewModel>())
    {
    }

    public LoginPage(LoginViewModel viewModel)
    {
        InitializeComponent();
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

    protected override void OnAppearing()
    {
        base.OnAppearing();
        ((LoginViewModel)BindingContext).RefreshAuthenticationOptions();
    }
}
