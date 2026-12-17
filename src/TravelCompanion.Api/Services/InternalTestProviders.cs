using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

// The original demo and planner fixtures intentionally leave Osaka empty.
internal sealed class InternalTestPlaces(IConfiguration configuration) : IPlaceSource
{
    private readonly bool betaCatalog = configuration.GetValue<bool>("BetaTesting:Enabled")
        || configuration.GetValue<bool>("InternalTesting:Enabled")
        && configuration.GetValue<bool>("InternalTesting:BetaCatalog");
    private readonly bool plannerCatalog = configuration.GetValue<bool>("InternalTesting:Enabled")
        && configuration.GetValue<bool>("InternalTesting:PlannerCatalog");

    public Task<PlaceSelection> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (betaCatalog)
            return Task.FromResult(InternalBetaCatalog.Create());
        List<YukuCatalogItem> items =
        [
            new("test-tokyo-1", "Demo A", "Tokyo", "place", 35.6812m, 139.7671m, Free: true),
            new("test-tokyo-2", "Demo B", "Tokyo", "place", 35.7042m, 139.7750m),
            new("test-kyoto-1", "Demo C", "Kyoto", "place", 35.0037m, 135.7688m, Free: true)
        ];
        if (plannerCatalog)
        {
            foreach (var city in new[] { "Tokyo", "Kyoto" })
            for (var index = 1; index <= 60; index++)
            {
                var food = index % 2 == 0;
                var latitude = city == "Tokyo" ? 35.6812m : 35.0037m;
                var longitude = city == "Tokyo" ? 139.7671m : 135.7688m;
                items.Add(new($"test-planner-{city}-{index}", $"{city} QA {index:00}", city,
                    food ? "restaurant" : "place", latitude + index * 0.0001m, longitude + index * 0.0001m,
                    food ? ["food", "restaurant", "breakfast", "lunch", "dinner"] : ["culture", "museum"],
                    FoodType: food ? "Ramen" : "Museo", FoodTypeEn: food ? "Ramen" : "Museum"));
            }
        }
        return Task.FromResult(new PlaceSelection(items, new HashSet<string>()));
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
