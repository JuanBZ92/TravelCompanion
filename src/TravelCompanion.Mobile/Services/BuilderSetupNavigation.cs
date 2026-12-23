using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public static class BuilderSetupNavigation
{
    public static Task OpenAsync() => OpenCoreAsync(null, null, null);

    public static Task OpenForPlaceAsync(RecommendationDto place, DateOnly? date = null, TimeOnly? time = null) =>
        OpenCoreAsync(place, date, time);

    private static Task OpenCoreAsync(RecommendationDto? place, DateOnly? date, TimeOnly? time)
    {
        var navigation = Shell.Current.Navigation;
        if (navigation.ModalStack.OfType<BuilderSetupPage>().Any()) return Task.CompletedTask;
        var page = MauiProgram.Services.GetRequiredService<BuilderSetupPage>();
        if (place is not null && !((BuilderSetupViewModel)page.BindingContext).PrepareReturn(place, date, time))
            return Task.CompletedTask;
        return navigation.PushModalAsync(page);
    }

    public static async Task CloseAsync()
    {
        if (Shell.Current.Navigation.ModalStack.LastOrDefault() is BuilderSetupPage)
            await Shell.Current.Navigation.PopModalAsync();
    }
}
