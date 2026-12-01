namespace StoreX.Api.Modules.Accounting.Contracts;

public interface IAccountBalanceQuery
{
    // One result for each distinct account id, in the order given.
    // An account without entries up to the date has a zero balance.
    // Throws ArgumentException when an id is empty.
    Task<IReadOnlyList<AccountBalanceResponse>> GetBalancesAsync(
        IReadOnlyCollection<Guid> accountIds,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default);
}
