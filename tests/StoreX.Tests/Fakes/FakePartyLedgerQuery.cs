using StoreX.Api.Modules.Accounting.Contracts;

namespace StoreX.Tests.Fakes;

public sealed class FakePartyLedgerQuery : IPartyLedgerQuery
{
    private readonly Dictionary<(PartyType, Guid), decimal> _balances = [];

    public void SetBalance(PartyType partyType, Guid partyId, decimal balance)
    {
        _balances[(partyType, partyId)] = balance;
    }

    public Task<PartyBalanceResponse> GetBalanceAsync(
        PartyType partyType,
        Guid partyId,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default)
    {
        _balances.TryGetValue((partyType, partyId), out var balance);

        var totalDebit = Math.Max(balance, 0m);
        var totalCredit = Math.Max(-balance, 0m);

        return Task.FromResult(new PartyBalanceResponse(
            partyType,
            partyId,
            asOfDate,
            totalDebit,
            totalCredit,
            balance));
    }

    public Task<PartyStatementResponse> GetStatementAsync(
        PartyType partyType,
        Guid partyId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default)
    {
        _balances.TryGetValue((partyType, partyId), out var balance);

        return Task.FromResult(new PartyStatementResponse(
            partyType,
            partyId,
            fromDate,
            toDate,
            balance,
            [],
            balance));
    }
}
