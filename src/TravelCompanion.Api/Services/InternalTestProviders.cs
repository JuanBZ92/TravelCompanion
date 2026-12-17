using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

// Fixtures for the opt-in internal run. Tokyo has both marker states and Osaka is empty.
internal sealed class InternalTestPlaces : IPlaceSource
{
    public Task<PlaceSelection> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new PlaceSelection(
        [
            new("test-tokyo-1", "Demo A", "Tokyo", "place", 35.6812m, 139.7671m, Free: true),
            new("test-tokyo-2", "Demo B", "Tokyo", "place", 35.7042m, 139.7750m),
            new("test-kyoto-1", "Demo C", "Kyoto", "place", 35.0037m, 135.7688m, Free: true)
        ], new HashSet<string>()));
    }
}

internal sealed class InternalTestRates : IExpenseRateService
{
    public Task<ExpenseRateDto?> GetAsync(string currency, string target, DateOnly date, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<ExpenseRateDto?>(currency == target ? new(currency, target, 1, date, "identity") : null);
    }
}
