using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public interface IReceiptPostingService
{
    // Posts the journal entry and moves the receipt from Draft to Confirmed.
    Task<Result<ReceiptResponse>> ConfirmAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    // Posts the reversing entry and moves the receipt from Confirmed to Reversed.
    Task<Result<ReceiptResponse>> ReverseAsync(
        Guid id,
        string? reason,
        CancellationToken cancellationToken = default);
}
