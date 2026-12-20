using System.ComponentModel;
using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Pages;

public partial class LoginPage : ContentPage
{
    private readonly LoginViewModel _viewModel;
    private async void OnDiagnosticsClicked(object? sender, EventArgs e) => await Services.ClientDiagnostics.ShareAsync(this);
    public LoginPage()
        : this(MauiProgram.Services.GetRequiredService<LoginViewModel>())
    {
    }

    public LoginPage(LoginViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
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
        Options.Text = EditorialUi.TextResource("KyotoLoginOptions");
        _viewModel.PropertyChanged -= OnWelcomeChanged;
        _viewModel.PropertyChanged += OnWelcomeChanged;
    }

    protected override void OnDisappearing()
    {
        _viewModel.PropertyChanged -= OnWelcomeChanged;
        _viewModel.Dismiss();
        PinSheet.Close(restoreFocus: false);
        AccessActions.IsVisible = false;
        base.OnDisappearing();
    }

    private void OnWelcomeChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(LoginViewModel.HasError) && _viewModel.HasError)
            EditorialUi.RevealError(Welcome, WelcomeError);
    }

    private void OnLandscapeSizeChanged(object? sender, EventArgs args)
    {
        if (sender is Image { Width: > 0 } image)
            image.HeightRequest = Math.Round(image.Width * 264 / 412);
    }

    private void OnOpenPin(object? sender, EventArgs args)
    {
        if (!_viewModel.IsBusy) PinSheet.Open(OpenPin, Welcome);
    }

    private void OnOptionsClicked(object? sender, EventArgs args)
    {
        AccessActions.IsVisible = !AccessActions.IsVisible;
        Options.Text = EditorialUi.TextResource(AccessActions.IsVisible ? "KyotoLoginHideOptions" : "KyotoLoginOptions");
        if (AccessActions.IsVisible)
            Dispatcher.Dispatch(async () => await Welcome.ScrollToAsync(AccessActions, ScrollToPosition.MakeVisible, true));
    }

    protected override bool OnBackButtonPressed() => PinSheet.Close() || base.OnBackButtonPressed();
}
