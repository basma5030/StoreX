namespace StoreX.Api.Modules.Accounting.Contracts;

/// <summary>
/// Statement of one account for a period. Balances are debit - credit.
/// </summary>
public sealed record AccountStatementResponse(
    Guid AccountId,
    string Code,
    string Name,
    string Type,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal OpeningBalance,
    IReadOnlyList<AccountStatementLine> Lines,
    decimal ClosingBalance);

public sealed record AccountStatementLine(
    Guid JournalEntryId,
    DateOnly EntryDate,
    string SourceType,
    Guid SourceId,
    string Description,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance,
    bool IsReversal,
    string? PartyType,
    Guid? PartyId);
