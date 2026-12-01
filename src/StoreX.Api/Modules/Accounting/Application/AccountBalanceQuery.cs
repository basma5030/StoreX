using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;

namespace StoreX.Api.Modules.Accounting.Application;

/// <summary>
/// Read-only account balances computed from journal lines.
/// Balance = total debit - total credit, for entries dated on or before the given date.
/// </summary>
public sealed class AccountBalanceQuery : IAccountBalanceQuery
{
    private readonly StoreXDbContext _dbContext;

    public AccountBalanceQuery(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<AccountBalanceResponse>> GetBalancesAsync(
        IReadOnlyCollection<Guid> accountIds,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(accountIds);

        if (accountIds.Any(id => id == Guid.Empty))
            throw new ArgumentException(
                "Account ids cannot be empty.", nameof(accountIds));

        var ids = accountIds.Distinct().ToList();

        if (ids.Count == 0)
            return [];

        var totals = await (
                from line in _dbContext.JournalLines.AsNoTracking()
                join entry in _dbContext.JournalEntries.AsNoTracking()
                    on line.JournalEntryId equals entry.Id
                where ids.Contains(line.AccountId) && entry.EntryDate <= asOfDate
                select new { line.AccountId, line.Debit, line.Credit })
            .GroupBy(row => row.AccountId)
            .Select(group => new
            {
                AccountId = group.Key,
                Debit = group.Sum(row => row.Debit),
                Credit = group.Sum(row => row.Credit)
            })
            .ToListAsync(cancellationToken);

        var byAccount = totals.ToDictionary(total => total.AccountId);

        var results = new List<AccountBalanceResponse>(ids.Count);

        foreach (var id in ids)
        {
            var debit = 0m;
            var credit = 0m;

            if (byAccount.TryGetValue(id, out var total))
            {
                debit = total.Debit;
                credit = total.Credit;
            }

            results.Add(new AccountBalanceResponse(
                id, asOfDate, debit, credit, debit - credit));
        }

        return results;
    }
}
