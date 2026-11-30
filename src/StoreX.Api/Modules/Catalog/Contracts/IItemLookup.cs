namespace StoreX.Api.Modules.Catalog.Contracts;

public interface IItemLookup
{
    Task<ItemLookupResponse?> FindByIdAsync(
        Guid itemId,
        CancellationToken cancellationToken = default);
}
