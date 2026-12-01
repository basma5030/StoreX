namespace StoreX.Api.Modules.Accounting.Contracts;

/// <summary>Total debit, total credit and balance (debit - credit) of one account up to a date.</summary>
public sealed record AccountBalanceResponse(
    Guid AccountId,
    DateOnly AsOfDate,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal Balance);
