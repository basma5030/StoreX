using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Application;

public interface IUnitService
{
    Task<Result<UnitResponse>> CreateAsync(
        CreateUnitRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<UnitResponse>> GetAllAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<UnitResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<UnitResponse>> UpdateAsync(
        Guid id,
        UpdateUnitRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<UnitResponse>> ChangeStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
