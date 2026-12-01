using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

/// <summary>
/// Reads the balance of a cashbox or a bank account from the ledger account behind it.
/// Nothing is stored, so the balance always matches the journal entries.
/// </summary>
public sealed class TreasuryBalanceQuery : ITreasuryBalanceQuery
{
    private readonly StoreXDbContext _dbContext;
    private readonly IAccountBalanceQuery _accountBalances;

    public TreasuryBalanceQuery(
        StoreXDbContext dbContext,
        IAccountBalanceQuery accountBalances)
    {
        _dbContext = dbContext;
        _accountBalances = accountBalances;
    }

    public async Task<Result<TreasuryBalanceResponse>> GetCashboxBalanceAsync(
        Guid cashboxId,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default)
    {
        var cashbox = await _dbContext.Cashboxes
            .AsNoTracking()
            .FirstOrDefaultAsync(existing => existing.Id == cashboxId, cancellationToken);

        if (cashbox is null)
            return Result<TreasuryBalanceResponse>.Failure(TreasuryErrors.CashboxNotFound);

        var balances = await _accountBalances.GetBalancesAsync(
            [cashbox.AccountId], asOfDate, cancellationToken);

        return Result<TreasuryBalanceResponse>.Success(ToResponse(
            cashbox.Id,
            TreasuryAccountType.Cashbox,
            cashbox.Code,
            cashbox.Name,
            cashbox.IsActive,
            cashbox.BranchId,
            balances[0]));
    }

    public async Task<Result<TreasuryBalanceResponse>> GetBankAccountBalanceAsync(
        Guid bankAccountId,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default)
    {
        var bankAccount = await _dbContext.BankAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(existing => existing.Id == bankAccountId, cancellationToken);

        if (bankAccount is null)
            return Result<TreasuryBalanceResponse>.Failure(TreasuryErrors.BankAccountNotFound);

        var balances = await _accountBalances.GetBalancesAsync(
            [bankAccount.AccountId], asOfDate, cancellationToken);

        return Result<TreasuryBalanceResponse>.Success(ToResponse(
            bankAccount.Id,
            TreasuryAccountType.BankAccount,
            bankAccount.Code,
            bankAccount.Name,
            bankAccount.IsActive,
            null,
            balances[0]));
    }

    public async Task<IReadOnlyList<TreasuryBalanceResponse>> GetAllAsync(
        DateOnly asOfDate,
        TreasuryAccountType? type = null,
        bool? isActive = null,
        CancellationToken cancellationToken = default)
    {
        var cashboxes = new List<Cashbox>();
        var bankAccounts = new List<BankAccount>();

        if (type is null or TreasuryAccountType.Cashbox)
        {
            var query = _dbContext.Cashboxes.AsNoTracking();

            if (isActive.HasValue)
            {
                var wanted = isActive.Value;
                query = query.Where(cashbox => cashbox.IsActive == wanted);
            }

            cashboxes = await query
                .OrderBy(cashbox => cashbox.Code)
                .ToListAsync(cancellationToken);
        }

        if (type is null or TreasuryAccountType.BankAccount)
        {
            var query = _dbContext.BankAccounts.AsNoTracking();

            if (isActive.HasValue)
            {
                var wanted = isActive.Value;
                query = query.Where(bankAccount => bankAccount.IsActive == wanted);
            }

            bankAccounts = await query
                .OrderBy(bankAccount => bankAccount.Code)
                .ToListAsync(cancellationToken);
        }

        var accountIds = cashboxes.Select(cashbox => cashbox.AccountId)
            .Concat(bankAccounts.Select(bankAccount => bankAccount.AccountId))
            .Distinct()
            .ToList();

        var balances = (await _accountBalances.GetBalancesAsync(
                accountIds, asOfDate, cancellationToken))
            .ToDictionary(balance => balance.AccountId);

        var results = new List<TreasuryBalanceResponse>(
            cashboxes.Count + bankAccounts.Count);

        foreach (var cashbox in cashboxes)
        {
            results.Add(ToResponse(
                cashbox.Id,
                TreasuryAccountType.Cashbox,
                cashbox.Code,
                cashbox.Name,
                cashbox.IsActive,
                cashbox.BranchId,
                balances[cashbox.AccountId]));
        }

        foreach (var bankAccount in bankAccounts)
        {
            results.Add(ToResponse(
                bankAccount.Id,
                TreasuryAccountType.BankAccount,
                bankAccount.Code,
                bankAccount.Name,
                bankAccount.IsActive,
                null,
                balances[bankAccount.AccountId]));
        }

        return results;
    }

    private static TreasuryBalanceResponse ToResponse(
        Guid id,
        TreasuryAccountType type,
        string code,
        string name,
        bool isActive,
        Guid? branchId,
        AccountBalanceResponse balance)
    {
        return new TreasuryBalanceResponse(
            id,
            type,
            code,
            name,
            isActive,
            branchId,
            balance.AccountId,
            balance.AsOfDate,
            balance.TotalDebit,
            balance.TotalCredit,
            balance.Balance);
    }
}
