using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Tests;

internal sealed class SyntheticPlaces(params YukuCatalogItem[] items) : IPlaceSource
{
    public Task<PlaceSelection> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new PlaceSelection(items, new HashSet<string>()));
    }
}
