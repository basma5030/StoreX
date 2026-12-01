using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public interface IReceiptService
{
    Task<Result<ReceiptResponse>> CreateAsync(
        CreateReceiptRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<ReceiptResponse>> GetAllAsync(
        PagedRequest request,
        string? search = null,
        DocumentStatus? status = null,
        Guid? branchId = null,
        Guid? customerId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default);

    Task<Result<ReceiptResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<ReceiptResponse>> UpdateAsync(
        Guid id,
        UpdateReceiptRequest request,
        CancellationToken cancellationToken = default);

    // Returns the id of the deleted draft.
    Task<Result<Guid>> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
