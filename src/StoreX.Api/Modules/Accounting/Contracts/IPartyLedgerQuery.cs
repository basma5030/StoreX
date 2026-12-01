namespace StoreX.Api.Modules.Accounting.Contracts;

/// <summary>
/// Read-only party balances and statements, computed from journal lines.
/// Only lines that carry a PartyType and PartyId are counted.
/// A reversed entry and its reversing entry both stay in the ledger, so they
/// cancel each other in the balance, and both appear in the statement.
/// This interface does not check that the party exists. The caller does that
/// through IPartyLookup. An unknown party returns a zero balance.
/// </summary>
public interface IPartyLedgerQuery
{
    Task<PartyBalanceResponse> GetBalanceAsync(
        PartyType partyType,
        Guid partyId,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default);

    Task<PartyStatementResponse> GetStatementAsync(
        PartyType partyType,
        Guid partyId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default);
}
