using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Application;

public interface IPriceProposalService
{
    Task<Result<PriceProposalResponse>> CreateAsync(
        CreatePriceProposalRequest request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<PriceProposalResponse>> GetAllAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PriceProposalResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<PriceProposalResponse>> ApproveAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<PriceProposalResponse>> RejectAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<PriceProposalResponse>> CancelAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
