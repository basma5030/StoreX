using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Application;

public interface IItemService
{
    Task<Result<ItemResponse>> CreateAsync(
        CreateItemRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<ItemResponse>> GetAllAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<ItemResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<ItemResponse>> UpdateAsync(
        Guid id,
        UpdateItemRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<ItemResponse>> ChangeStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
