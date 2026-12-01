using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Application;

public interface IAccountingPeriodService
{
    Task<Result<AccountingPeriodResponse>> CreateAsync(
        CreateAccountingPeriodRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<AccountingPeriodResponse>> GetAllAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<AccountingPeriodResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<AccountingPeriodResponse>> UpdateAsync(
        Guid id,
        UpdateAccountingPeriodRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<AccountingPeriodResponse>> CloseAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<AccountingPeriodResponse>> ReopenAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
