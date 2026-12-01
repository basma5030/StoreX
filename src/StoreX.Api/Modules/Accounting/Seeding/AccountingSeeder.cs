using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Seeding;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Seeding;

/// <summary>
/// Seeds a demo chart of accounts (including every system account) and a
/// period for the current year. It runs only in the Development environment
/// and is safe to run many times: existing accounts and periods are kept.
/// </summary>
public sealed class AccountingSeeder : IStoreXSeeder
{
    private sealed record AccountSeed(
        string Code,
        string Name,
        AccountType Type,
        bool IsPostable,
        string? ParentCode = null,
        string? SystemKey = null);

    // Parents always come before their children.
    private static readonly AccountSeed[] Chart =
    [
        new("1", "Assets", AccountType.Asset, false),
        new("11", "Current Assets", AccountType.Asset, false, "1"),
        new("1110", "Cash", AccountType.Asset, true, "11", SystemAccountKeys.Cash),
        new("1120", "Bank", AccountType.Asset, true, "11", SystemAccountKeys.Bank),
        new("1130", "Accounts Receivable", AccountType.Asset, true, "11", SystemAccountKeys.Receivables),
        new("1140", "Inventory", AccountType.Asset, true, "11", SystemAccountKeys.Inventory),

        new("2", "Liabilities", AccountType.Liability, false),
        new("21", "Current Liabilities", AccountType.Liability, false, "2"),
        new("2110", "Accounts Payable", AccountType.Liability, true, "21", SystemAccountKeys.Payables),

        new("3", "Equity", AccountType.Equity, false),
        new("3100", "Owner's Capital", AccountType.Equity, true, "3"),

        new("4", "Revenue", AccountType.Revenue, false),
        new("4100", "Sales", AccountType.Revenue, true, "4", SystemAccountKeys.Sales),
        new("4200", "Sales Returns", AccountType.Revenue, true, "4", SystemAccountKeys.SalesReturns),

        new("5", "Expenses", AccountType.Expense, false),
        new("5100", "Purchases", AccountType.Expense, true, "5", SystemAccountKeys.Purchases),
        new("5200", "Purchase Returns", AccountType.Expense, true, "5", SystemAccountKeys.PurchaseReturns),
        new("5300", "Cost of Goods Sold", AccountType.Expense, true, "5", SystemAccountKeys.CostOfGoodsSold)
    ];

    private readonly StoreXDbContext _dbContext;
    private readonly IClock _clock;
    private readonly IHostEnvironment _environment;

    public AccountingSeeder(
        StoreXDbContext dbContext,
        IClock clock,
        IHostEnvironment environment)
    {
        _dbContext = dbContext;
        _clock = clock;
        _environment = environment;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if (!_environment.IsDevelopment())
            return;

        await SeedAccountsAsync(cancellationToken);
        await SeedCurrentYearPeriodAsync(cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedAccountsAsync(CancellationToken cancellationToken)
    {
        var codes = Chart.Select(seed => seed.Code).ToList();

        var accountsByCode = await _dbContext.Accounts
            .Where(account => codes.Contains(account.Code))
            .ToDictionaryAsync(account => account.Code, cancellationToken);

        var usedSystemKeys = (await _dbContext.Accounts
                .Where(account => account.SystemKey != null)
                .Select(account => account.SystemKey!)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        foreach (var seed in Chart)
        {
            if (accountsByCode.ContainsKey(seed.Code))
                continue;

            Guid? parentId = null;

            if (seed.ParentCode is not null)
            {
                if (!accountsByCode.TryGetValue(seed.ParentCode, out var parent))
                    continue;

                parentId = parent.Id;
            }

            // A system key can belong to one account only.
            var systemKey =
                seed.SystemKey is not null && usedSystemKeys.Add(seed.SystemKey)
                    ? seed.SystemKey
                    : null;

            var account = new Account(
                seed.Code,
                seed.Name,
                seed.Type,
                seed.IsPostable,
                parentId,
                systemKey);

            _dbContext.Accounts.Add(account);
            accountsByCode[seed.Code] = account;
        }
    }

    private async Task SeedCurrentYearPeriodAsync(CancellationToken cancellationToken)
    {
        var year = _clock.UtcNow.Year;
        var start = new DateOnly(year, 1, 1);
        var end = new DateOnly(year, 12, 31);

        var overlaps = await _dbContext.AccountingPeriods.AnyAsync(
            period => period.StartDate <= end && period.EndDate >= start,
            cancellationToken);

        if (overlaps)
            return;

        _dbContext.AccountingPeriods.Add(
            new AccountingPeriod($"Fiscal year {year}", start, end));
    }
}
