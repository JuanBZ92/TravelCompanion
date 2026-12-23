using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Pages;

// Keep a single theme binding per color when CollectionView recycles a date.
// Opposing DataTriggers can leave the old text color on a live theme change.
public sealed class ScheduleDayButton : Button
{
    public static readonly BindableProperty IsDaySelectedProperty = BindableProperty.Create(
        nameof(IsDaySelected), typeof(bool), typeof(ScheduleDayButton), false,
        propertyChanged: (target, _, _) => ((ScheduleDayButton)target).ApplyColors());

    public bool IsDaySelected
    {
        get => (bool)GetValue(IsDaySelectedProperty);
        set => SetValue(IsDaySelectedProperty, value);
    }

    public ScheduleDayButton() => ApplyColors();

    private void ApplyColors()
    {
        var ink = IsDaySelected ? "RevActionText" : "RevInk";
        this.SetAppThemeColor(TextColorProperty, RevampPalette.Get(ink, AppTheme.Light), RevampPalette.Get(ink, AppTheme.Dark));
        this.SetAppThemeColor(BackgroundColorProperty,
            IsDaySelected ? RevampPalette.Get("RevAction", AppTheme.Light) : Colors.Transparent,
            IsDaySelected ? RevampPalette.Get("RevAction", AppTheme.Dark) : Colors.Transparent);
    }
}
