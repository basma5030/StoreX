using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public interface ICashTransferPostingService
{
    // Posts the journal entry and moves the transfer from Draft to Confirmed.
    Task<Result<CashTransferResponse>> ConfirmAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    // Posts the reversing entry and moves the transfer from Confirmed to Reversed.
    Task<Result<CashTransferResponse>> ReverseAsync(
        Guid id,
        string? reason,
        CancellationToken cancellationToken = default);
}
