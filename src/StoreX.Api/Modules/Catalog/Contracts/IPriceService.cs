namespace StoreX.Api.Modules.Catalog.Contracts;

public interface IPriceService
{
   
    Task<PriceResponse?> GetPriceAtAsync(
        Guid itemId,
        DateTime atUtc,
        CancellationToken cancellationToken = default);

    
    Task<IReadOnlyList<PriceResponse>> GetPricesAtAsync(
        IEnumerable<Guid> itemIds,
        DateTime atUtc,
        CancellationToken cancellationToken = default);
}
