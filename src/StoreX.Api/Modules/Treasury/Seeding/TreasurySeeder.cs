using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Seeding;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Api.Modules.Treasury.Seeding;

/// <summary>
/// Adds a demo cashbox, a demo bank account and a few draft documents.
/// Runs in Development only. Safe to run again: existing codes and numbers are skipped.
/// Anything it needs that is missing (branch, ledger accounts, parties) is skipped quietly.
/// Documents stay as drafts: confirming them goes through the posting services.
/// </summary>
public sealed class TreasurySeeder : IStoreXSeeder
{
    private const string DemoCashboxCode = "CB-001";
    private const string DemoBankAccountCode = "BA-001";
    private const string DemoCustomerCode = "CUS-002";
    private const string DemoSupplierCode = "SUP-001";

    private readonly StoreXDbContext _dbContext;
    private readonly IHostEnvironment _environment;
    private readonly IAccountLookup _accountLookup;

    public TreasurySeeder(
        StoreXDbContext dbContext,
        IHostEnvironment environment,
        IAccountLookup accountLookup)
    {
        _dbContext = dbContext;
        _environment = environment;
        _accountLookup = accountLookup;
    }

    public async Task SeedAsync(
        CancellationToken cancellationToken = default)
    {
        if (!_environment.IsDevelopment())
            return;

        var branchId = await _dbContext.Branches
            .Where(branch => branch.IsActive)
            .OrderBy(branch => branch.Code)
            .Select(branch => (Guid?)branch.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var cashbox = branchId is null
            ? null
            : await EnsureCashboxAsync(branchId.Value, cancellationToken);

        var bankAccount = await EnsureBankAccountAsync(cancellationToken);

        var customerId = await _dbContext.Customers
            .Where(customer => customer.Code == DemoCustomerCode)
            .Select(customer => (Guid?)customer.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var supplierId = await _dbContext.Suppliers
            .Where(supplier => supplier.Code == DemoSupplierCode)
            .Select(supplier => (Guid?)supplier.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        if (customerId is not null && cashbox is not null)
        {
            await AddReceiptAsync(
                "RCT-000001", cashbox.BranchId, today,
                TreasuryAccountType.Cashbox, cashbox.Id,
                customerId.Value, 1500m, "Demo receipt into the cashbox",
                cancellationToken);
        }

        if (customerId is not null && bankAccount is not null && branchId is not null)
        {
            await AddReceiptAsync(
                "RCT-000002", branchId.Value, today,
                TreasuryAccountType.BankAccount, bankAccount.Id,
                customerId.Value, 3000m, "Demo receipt into the bank",
                cancellationToken);
        }

        if (supplierId is not null && cashbox is not null)
        {
            await AddPaymentAsync(
                "PAY-000001", cashbox.BranchId, today,
                TreasuryAccountType.Cashbox, cashbox.Id,
                supplierId.Value, 700m, "Demo payment from the cashbox",
                cancellationToken);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<Cashbox?> EnsureCashboxAsync(
        Guid branchId,
        CancellationToken cancellationToken)
    {
        var existing = await _dbContext.Cashboxes
            .FirstOrDefaultAsync(
                cashbox => cashbox.Code == DemoCashboxCode, cancellationToken);

        if (existing is not null)
            return existing;

        // One cashbox per branch.
        var branchHasCashbox = await _dbContext.Cashboxes
            .AnyAsync(cashbox => cashbox.BranchId == branchId, cancellationToken);

        if (branchHasCashbox)
            return null;

        var ledgerId = await FindFreeLedgerAsync(
            SystemAccountKeys.Cash, cancellationToken);

        if (ledgerId is null)
            return null;

        var created = new Cashbox(
            DemoCashboxCode, "Main Cashbox", branchId, ledgerId.Value);

        _dbContext.Cashboxes.Add(created);

        return created;
    }

    private async Task<BankAccount?> EnsureBankAccountAsync(
        CancellationToken cancellationToken)
    {
        var existing = await _dbContext.BankAccounts
            .FirstOrDefaultAsync(
                bankAccount => bankAccount.Code == DemoBankAccountCode,
                cancellationToken);

        if (existing is not null)
            return existing;

        var ledgerId = await FindFreeLedgerAsync(
            SystemAccountKeys.Bank, cancellationToken);

        if (ledgerId is null)
            return null;

        var created = new BankAccount(
            DemoBankAccountCode, "Main Bank Account",
            "National Bank", "100200300", ledgerId.Value);

        _dbContext.BankAccounts.Add(created);

        return created;
    }

    // The ledger account of a system key, when it can be used and nothing else uses it.
    private async Task<Guid?> FindFreeLedgerAsync(
        string systemKey,
        CancellationToken cancellationToken)
    {
        var account = await _accountLookup.FindBySystemKeyAsync(
            systemKey, cancellationToken);

        if (account is null || !account.IsActive || !account.IsPostable)
            return null;

        var usedByCashbox = await _dbContext.Cashboxes
            .AnyAsync(cashbox => cashbox.AccountId == account.Id, cancellationToken);

        if (usedByCashbox)
            return null;

        var usedByBank = await _dbContext.BankAccounts
            .AnyAsync(bankAccount => bankAccount.AccountId == account.Id, cancellationToken);

        return usedByBank ? null : account.Id;
    }

    private async Task AddReceiptAsync(
        string number,
        Guid branchId,
        DateOnly date,
        TreasuryAccountType accountType,
        Guid treasuryAccountId,
        Guid customerId,
        decimal amount,
        string description,
        CancellationToken cancellationToken)
    {
        var exists = await _dbContext.Receipts
            .AnyAsync(receipt => receipt.Number == number, cancellationToken);

        if (exists)
            return;

        _dbContext.Receipts.Add(new Receipt(
            number, branchId, date, accountType, treasuryAccountId,
            customerId, amount, description));
    }

    private async Task AddPaymentAsync(
        string number,
        Guid branchId,
        DateOnly date,
        TreasuryAccountType accountType,
        Guid treasuryAccountId,
        Guid supplierId,
        decimal amount,
        string description,
        CancellationToken cancellationToken)
    {
        var exists = await _dbContext.Payments
            .AnyAsync(payment => payment.Number == number, cancellationToken);

        if (exists)
            return;

        _dbContext.Payments.Add(new Payment(
            number, branchId, date, accountType, treasuryAccountId,
            supplierId, amount, description));
    }
}
