using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public interface IPaymentService
{
    Task<Result<PaymentResponse>> CreateAsync(
        CreatePaymentRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<PaymentResponse>> GetAllAsync(
        PagedRequest request,
        string? search = null,
        DocumentStatus? status = null,
        Guid? branchId = null,
        Guid? supplierId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default);

    Task<Result<PaymentResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<PaymentResponse>> UpdateAsync(
        Guid id,
        UpdatePaymentRequest request,
        CancellationToken cancellationToken = default);

    // Returns the id of the deleted draft.
    Task<Result<Guid>> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
