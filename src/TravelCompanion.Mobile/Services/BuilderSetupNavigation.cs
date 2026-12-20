using TravelCompanion.Mobile.Pages;

namespace TravelCompanion.Mobile.Services;

public static class BuilderSetupNavigation
{
    private static int _opening;

    public static async Task OpenAsync()
    {
        if (Interlocked.Exchange(ref _opening, 1) != 0) return;
        try
        {
            var navigation = Shell.Current.Navigation;
            if (navigation.ModalStack.OfType<BuilderSetupPage>().Any()) return;
            await navigation.PushModalAsync(MauiProgram.Services.GetRequiredService<BuilderSetupPage>());
        }
        finally { Interlocked.Exchange(ref _opening, 0); }
    }

    public static async Task CloseAsync()
    {
        if (Shell.Current.Navigation.ModalStack.LastOrDefault() is BuilderSetupPage)
            await Shell.Current.Navigation.PopModalAsync();
    }
}
