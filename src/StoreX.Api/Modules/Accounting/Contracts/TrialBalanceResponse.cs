namespace StoreX.Api.Modules.Accounting.Contracts;

/// <summary>
/// Trial balance for a period. Balances are debit - credit.
/// TotalPeriodDebit always equals TotalPeriodCredit, and the opening and
/// closing totals are zero, because every journal entry is balanced.
/// </summary>
public sealed record TrialBalanceResponse(
    DateOnly FromDate,
    DateOnly ToDate,
    IReadOnlyList<TrialBalanceLine> Lines,
    decimal TotalOpeningBalance,
    decimal TotalPeriodDebit,
    decimal TotalPeriodCredit,
    decimal TotalClosingBalance);

public sealed record TrialBalanceLine(
    Guid AccountId,
    string Code,
    string Name,
    string Type,
    decimal OpeningBalance,
    decimal PeriodDebit,
    decimal PeriodCredit,
    decimal ClosingBalance);
