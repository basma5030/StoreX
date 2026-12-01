using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public interface ICashboxService
{
    Task<Result<CashboxResponse>> CreateAsync(
        CreateCashboxRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<CashboxResponse>> GetAllAsync(
        PagedRequest request,
        string? search = null,
        bool? isActive = null,
        CancellationToken cancellationToken = default);

    Task<Result<CashboxResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<CashboxResponse>> UpdateAsync(
        Guid id,
        UpdateCashboxRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<CashboxResponse>> ChangeStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default);
}
