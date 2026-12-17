using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

public sealed class InternalReviewTests
{
    [Fact]
    public async Task Internal_review_neither_purchases_nor_recovers_store_receipts()
    {
        IStorePurchaseService store = new InternalTestStore();
        Assert.Equal(StoreProvider.AdminPin, store.Provider);
        Assert.False((await store.GetProductAsync("synthetic")).IsAvailable);
        var result = await store.PurchaseAsync("synthetic", "synthetic");
        Assert.Equal(PurchaseIntentState.Failed, result.State);
        Assert.Equal(StoreEnvironment.Sandbox, result.Environment);
        Assert.Null(result.Evidence);
        Assert.Empty(await store.RestoreAsync());
        await store.FinishAsync("synthetic");
    }
}
