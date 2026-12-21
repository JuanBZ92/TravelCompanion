using System.ComponentModel;
using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Pages;

public partial class PinAccessSheet : ContentView
{
    private readonly LoginViewModel _viewModel;
    private VisualElement? _trigger;
    private VisualElement? _backdrop;
    private Action<bool>? _nativeAccessibility;

    partial void PrepareNativeAccessibility(VisualElement backdrop);

    public PinAccessSheet()
    {
        InitializeComponent();
#if ANDROID
        PinEntry.HandlerChanged += (_, _) =>
        {
            if (PinEntry.Handler?.PlatformView is Android.Widget.EditText native)
                native.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
        };
#endif
        BindingContext = _viewModel = MauiProgram.Services.GetRequiredService<LoginViewModel>();
        SizeChanged += FitPanel;
        SheetBody.SizeChanged += FitPanel;
        SheetHeader.SizeChanged += FitPanel;
        SheetScroll.SizeChanged += KeepEntryVisible;
    }

    private void FitPanel(object? sender, EventArgs args)
    {
        if (Height <= 0 || SheetHeader.Height <= 0 || SheetBody.Height <= 0) return;
        // The fixed header keeps Close reachable. Only the form scrolls when the keyboard
        // or larger type leaves less space than the measured content needs.
        Panel.HeightRequest = Math.Min(Height, Math.Ceiling(SheetHeader.Height + SheetBody.Height));
    }

    private async void KeepEntryVisible(object? sender, EventArgs args)
    {
        if (IsVisible && PinEntry.IsFocused && SheetScroll.Handler is not null)
            await SheetScroll.ScrollToAsync(PinEntry, ScrollToPosition.MakeVisible, false);
    }

    public void Open(VisualElement trigger, VisualElement backdrop)
    {
        if (IsVisible) return;
        _trigger = trigger;
        _backdrop = backdrop;
        PrepareNativeAccessibility(backdrop);
        backdrop.SetValue(AutomationProperties.ExcludedWithChildrenProperty, true);
        _viewModel.RefreshAuthenticationOptions();
        _viewModel.PropertyChanged += OnAccessChanged;
        IsVisible = true;
        _nativeAccessibility?.Invoke(true);
        Dispatcher.Dispatch(async () =>
        {
            if (!IsVisible || SheetScroll.Handler is null) return;
            await SheetScroll.ScrollToAsync(0, 0, false);
            if (IsVisible && Heading.Handler is not null) Heading.SetSemanticFocus();
        });
    }

    public bool Close(bool restoreFocus = true)
    {
        if (!IsVisible) return false;
        // Consume Back and taps after commit. Shell still dismisses the sheet on departure.
        if (restoreFocus && _viewModel.IsSwitchCommitted) return true;
        _viewModel.PropertyChanged -= OnAccessChanged;
        _viewModel.Dismiss();
        _ = DismissKeyboardAsync();
        IsVisible = false;
        _backdrop?.ClearValue(AutomationProperties.ExcludedWithChildrenProperty);
        _nativeAccessibility?.Invoke(false);
        _nativeAccessibility = null;
        _backdrop = null;
        var trigger = _trigger;
        _trigger = null;
        if (restoreFocus && trigger is not null)
            Dispatcher.Dispatch(() =>
            {
                if (IsVisible || trigger.Handler is null) return;
                trigger.Focus();
                trigger.SetSemanticFocus();
            });
        return true;
    }

    private void OnClose(object? sender, EventArgs args) => Close();

    private async Task DismissKeyboardAsync()
    {
        if (PinEntry.Handler is null) return;
        PinEntry.Unfocus();
        try { await PinEntry.HideSoftInputAsync(CancellationToken.None); }
        catch (Exception) when (PinEntry.Handler is null || !IsVisible) { }
        catch (Exception) { Services.ClientDiagnostics.Record("keyboard_dismiss_failed"); }
    }

    private void OnAccessChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(LoginViewModel.IsBusy) && _viewModel.IsBusy)
            _ = DismissKeyboardAsync();
        if (args.PropertyName == nameof(LoginViewModel.HasError) && _viewModel.HasError)
            EditorialUi.RevealError(SheetScroll, PinError);
    }
}
