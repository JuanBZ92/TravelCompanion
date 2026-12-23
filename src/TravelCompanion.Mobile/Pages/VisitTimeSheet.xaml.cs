namespace TravelCompanion.Mobile.Pages;

public partial class VisitTimeSheet : ContentView
{
    public VisitTimeSheet()
    {
        InitializeComponent();
        SizeChanged += UpdateHeight;
        Body.Content.SizeChanged += UpdateHeight;
        Error.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsVisible) && Error.IsVisible)
                EditorialUi.RevealError(Body, Error);
        };
    }

    private void UpdateHeight(object? sender, EventArgs e)
    {
        if (Height <= 48 || Body.Content.Height <= 0) return;
        // A ScrollView may otherwise occupy the whole map even for just two slots.
        var height = Math.Min(Height - 24, Math.Ceiling(Body.Content.Height));
        if (Math.Abs(Sheet.HeightRequest - height) >= 1) Sheet.HeightRequest = height;
    }
}
