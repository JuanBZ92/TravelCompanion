global using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Shared.Dtos;

public static class MainThread
{
    public static void BeginInvokeOnMainThread(Action action) => action();
}

public interface IQueryAttributable
{
    void ApplyQueryAttributes(IDictionary<string, object> query);
}

namespace TravelCompanion.Mobile.Services
{
    public static class GoogleMapsLauncher
    {
        public static Func<RecommendationDto, Task<bool>>? OpenRecommendation { get; set; }
        public static Task<bool> OpenAsync(RecommendationDto recommendation) =>
            OpenRecommendation?.Invoke(recommendation) ?? Task.FromResult(true);
        public static Task<bool> OpenAsync(decimal latitude, decimal longitude) => throw new NotSupportedException();
        public static Task<bool> OpenAsync(string query, string? providerPlaceId = null) => throw new NotSupportedException();
    }
}
