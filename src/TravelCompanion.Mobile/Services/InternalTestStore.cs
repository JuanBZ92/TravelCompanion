using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

// Internal builds must never initialize billing, including product lookup and pending receipts.
internal sealed class InternalTestStore : IStorePurchaseService
{
    public StoreProvider Provider => StoreProvider.AdminPin;

    public Task<StoreProductOffer> GetProductAsync(string productId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new StoreProductOffer(productId, null, null, false));

    public Task<StorePurchaseResult> PurchaseAsync(string productId, string opaqueAccountId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new StorePurchaseResult(PurchaseIntentState.Failed, null, StoreEnvironment.Sandbox));

    public Task<IReadOnlyList<string>> RestoreAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>([]);

    public Task FinishAsync(string evidence, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
