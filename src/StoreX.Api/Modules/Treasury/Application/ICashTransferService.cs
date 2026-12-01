using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public interface ICashTransferService
{
    Task<Result<CashTransferResponse>> CreateAsync(
        CreateCashTransferRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<CashTransferResponse>> GetAllAsync(
        PagedRequest request,
        string? search = null,
        DocumentStatus? status = null,
        Guid? fromCashboxId = null,
        Guid? toCashboxId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default);

    Task<Result<CashTransferResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<CashTransferResponse>> UpdateAsync(
        Guid id,
        UpdateCashTransferRequest request,
        CancellationToken cancellationToken = default);

    // Returns the id of the deleted draft.
    Task<Result<Guid>> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
