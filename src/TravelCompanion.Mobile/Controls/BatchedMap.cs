#if !WINDOWS
using Microsoft.Maui.Maps;
using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Controls;

public sealed class BatchedMap : Microsoft.Maui.Controls.Maps.Map
{
    private static readonly BindableProperty NativeThemeProperty = BindableProperty.Create(
        nameof(NativeTheme), typeof(AppTheme), typeof(BatchedMap), AppTheme.Unspecified);

    internal AppTheme NativeTheme => (AppTheme)GetValue(NativeThemeProperty);

    internal void BindNativeTheme()
    {
        SetDynamicResource(BackgroundColorProperty, "RevMapBase");
        this.SetAppTheme(NativeThemeProperty, AppTheme.Light, AppTheme.Dark);
#if IOS || MACCATALYST
        Platforms.Apple.NativeMapTheme.Configure(this);
#endif
    }

    private readonly MapUpdateBatch updates;
    public BatchedMap() => updates = new(property => Handler?.UpdateValue(property));
    public BatchedMap(MapSpan region) : base(region) => updates = new(property => Handler?.UpdateValue(property));
    public IDisposable BeginUpdate() => updates.Begin();
    internal bool DeferUpdate(string property) => updates.Defer(property);
}
#endif
