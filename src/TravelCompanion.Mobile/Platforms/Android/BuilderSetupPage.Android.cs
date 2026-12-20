using System.Runtime.CompilerServices;
using ColorStateList = global::Android.Content.Res.ColorStateList;
using EditText = global::Android.Widget.EditText;

namespace TravelCompanion.Mobile.Pages;

public partial class BuilderSetupPage
{
    private sealed record NativeTint(ColorStateList? Value);
    private static readonly ConditionalWeakTable<EditText, NativeTint> OriginalTints = new();

    // Free supplies the underline in XAML. Preserve even a null native tint on recycled fields.
    partial void SetNativeUnderlineHidden(View field, bool hidden)
    {
        if (field.Handler?.PlatformView is not EditText input) return;
        if (hidden)
        {
            OriginalTints.GetValue(input, static control => new NativeTint(control.BackgroundTintList));
            input.BackgroundTintList = ColorStateList.ValueOf(global::Android.Graphics.Color.Transparent);
        }
        else if (OriginalTints.TryGetValue(input, out var original))
        {
            input.BackgroundTintList = original.Value;
            OriginalTints.Remove(input);
        }
    }
}
