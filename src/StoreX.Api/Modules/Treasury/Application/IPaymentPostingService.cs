using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public interface IPaymentPostingService
{
    // Posts the journal entry and moves the payment from Draft to Confirmed.
    Task<Result<PaymentResponse>> ConfirmAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    // Posts the reversing entry and moves the payment from Confirmed to Reversed.
    Task<Result<PaymentResponse>> ReverseAsync(
        Guid id,
        string? reason,
        CancellationToken cancellationToken = default);
}
