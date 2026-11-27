using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Application;

public interface ICategoryService
{
    Task<Result<CategoryResponse>> CreateAsync(
        CreateCategoryRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<CategoryResponse>> GetAllAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<CategoryResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<CategoryResponse>> UpdateAsync(
        Guid id,
        UpdateCategoryRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<CategoryResponse>> ChangeStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
