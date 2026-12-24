using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile.Pages;

public partial class VisitTimeSheet : ContentView
{
    public VisitTimeSheet()
    {
        InitializeComponent();
        SizeChanged += UpdateHeight;
        Body.Content.SizeChanged += UpdateHeight;
        Prompt.PropertyChanged += (sender, e) =>
        {
            if (e.PropertyName == nameof(Label.Text) && Body.ScrollY > 0)
                _ = Body.ScrollToAsync(0, 0, false);
        };
        Error.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsVisible) && Error.IsVisible)
                EditorialUi.RevealError(Body, Error);
        };
    }

    private void OnChoiceChanged(object? sender, EventArgs e)
    {
        if (sender is not Button { BindingContext: VisitChoice choice } button) return;
        button.SetDynamicResource(BackgroundColorProperty, choice.Suggested ? "RevSoft" : "RevCard");
        if (choice.Icon is not null)
            button.SetAppTheme<ImageSource>(Button.ImageSourceProperty, choice.Icon, choice.NightIcon!);
        else if (choice.Edit.HasValue)
            button.SetAppTheme<ImageSource>(Button.ImageSourceProperty, "rev_pencil.png", "rev_pencil_night.png");
        else button.ImageSource = null;
    }

    public bool TryBack()
    {
        if (BindingContext is not ItineraryItemEditorViewModel { CanGoBack: true } model) return false;
        model.PreviousVisitStep();
        return true;
    }

    private void UpdateHeight(object? sender, EventArgs e)
    {
        if (Height <= 48 || Body.Content.Height <= 0) return;
        // A ScrollView may otherwise occupy the whole map even for just two slots.
        var height = Math.Min(Height - 24, Math.Ceiling(Body.Content.Height));
        if (Math.Abs(Sheet.HeightRequest - height) >= 1) Sheet.HeightRequest = height;
    }
}
