global using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Shared.Dtos;

public interface IQueryAttributable
{
    void ApplyQueryAttributes(IDictionary<string, object> query);
}

namespace TravelCompanion.Mobile.Services
{
    public static class GoogleMapsLauncher
    {
        public static Task<bool> OpenAsync(RecommendationDto recommendation) => Task.FromResult(true);
    }
}
