using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public interface ITreasuryBalanceQuery
{
    Task<Result<TreasuryBalanceResponse>> GetCashboxBalanceAsync(
        Guid cashboxId,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default);

    Task<Result<TreasuryBalanceResponse>> GetBankAccountBalanceAsync(
        Guid bankAccountId,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default);

    // Every cashbox and bank account (cashboxes first, then by code).
    Task<IReadOnlyList<TreasuryBalanceResponse>> GetAllAsync(
        DateOnly asOfDate,
        TreasuryAccountType? type = null,
        bool? isActive = null,
        CancellationToken cancellationToken = default);
}
