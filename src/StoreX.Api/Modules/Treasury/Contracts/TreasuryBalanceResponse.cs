using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Api.Modules.Treasury.Contracts;

/// <summary>Balance of a cashbox or a bank account up to a date. Positive = money on hand.</summary>
public sealed record TreasuryBalanceResponse(
    Guid TreasuryAccountId,
    TreasuryAccountType TreasuryAccountType,
    string Code,
    string Name,
    bool IsActive,
    Guid? BranchId,
    Guid AccountId,
    DateOnly AsOfDate,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal Balance);
