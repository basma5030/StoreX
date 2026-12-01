namespace StoreX.Api.Modules.Accounting.Contracts;

/// <summary>
/// A party statement for a period: the opening balance, the movements in
/// order, and the closing balance.
/// </summary>
public sealed record PartyStatementResponse(
    PartyType PartyType,
    Guid PartyId,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal OpeningBalance,
    IReadOnlyList<PartyStatementLine> Lines,
    decimal ClosingBalance);

/// <summary>
/// One movement in a party statement. RunningBalance is the balance after
/// this line. IsReversal is true for an entry that reverses another entry.
/// </summary>
public sealed record PartyStatementLine(
    Guid JournalEntryId,
    DateOnly EntryDate,
    string SourceType,
    Guid SourceId,
    string Description,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance,
    bool IsReversal);
