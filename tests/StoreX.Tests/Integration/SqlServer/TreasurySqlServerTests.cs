using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Tests.Infrastructure.SqlServer;
using Xunit;

namespace StoreX.Tests.Integration.SqlServer;

[Collection(SqlServerTestCollection.Name)]
public sealed class TreasurySqlServerTests
{
    private static readonly DateOnly Date = new(2026, 1, 15);

    private readonly SqlServerTestFixture _fixture;

    public TreasurySqlServerTests(SqlServerTestFixture fixture)
    {
        _fixture = fixture;
    }

    // ---------- Unique numbers and codes ----------

    [SqlServerFact]
    public async Task Database_Should_Reject_Duplicate_Receipt_Numbers()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var number = UniqueNumber("RCT");

        dbContext.Receipts.Add(NewReceipt(number));
        await dbContext.SaveChangesAsync();

        dbContext.Receipts.Add(NewReceipt(number));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task Database_Should_Reject_Duplicate_Payment_Numbers()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var number = UniqueNumber("PAY");

        dbContext.Payments.Add(NewPayment(number));
        await dbContext.SaveChangesAsync();

        dbContext.Payments.Add(NewPayment(number));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task Database_Should_Reject_Duplicate_Cash_Transfer_Numbers()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var number = UniqueNumber("TRF");

        dbContext.CashTransfers.Add(NewTransfer(number));
        await dbContext.SaveChangesAsync();

        dbContext.CashTransfers.Add(NewTransfer(number));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task Database_Should_Reject_Duplicate_Cashbox_Codes()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var code = UniqueCode();

        dbContext.Cashboxes.Add(
            new Cashbox(code, "First", Guid.NewGuid(), Guid.NewGuid()));
        await dbContext.SaveChangesAsync();

        dbContext.Cashboxes.Add(
            new Cashbox(code, "Second", Guid.NewGuid(), Guid.NewGuid()));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task Database_Should_Reject_A_Second_Cashbox_In_The_Same_Branch()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var branchId = Guid.NewGuid();

        dbContext.Cashboxes.Add(
            new Cashbox(UniqueCode(), "First", branchId, Guid.NewGuid()));
        await dbContext.SaveChangesAsync();

        dbContext.Cashboxes.Add(
            new Cashbox(UniqueCode(), "Second", branchId, Guid.NewGuid()));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task Database_Should_Reject_Duplicate_Bank_Account_Codes()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var code = UniqueCode();

        dbContext.BankAccounts.Add(
            new BankAccount(code, "First", "Bank", "111", Guid.NewGuid()));
        await dbContext.SaveChangesAsync();

        dbContext.BankAccounts.Add(
            new BankAccount(code, "Second", "Bank", "222", Guid.NewGuid()));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    // ---------- Journal entry links ----------

    [SqlServerFact]
    public async Task Database_Should_Reject_Two_Receipts_Linked_To_The_Same_Journal_Entry()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var journalEntryId = Guid.NewGuid();

        var first = NewReceipt(UniqueNumber("RCT"));
        first.Confirm(journalEntryId, DateTime.UtcNow);

        var second = NewReceipt(UniqueNumber("RCT"));
        second.Confirm(journalEntryId, DateTime.UtcNow);

        dbContext.Receipts.AddRange(first, second);

        await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task Database_Should_Allow_Many_Drafts_Without_A_Journal_Entry()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var numbers = new[]
        {
            UniqueNumber("RCT"), UniqueNumber("RCT"), UniqueNumber("RCT")
        };

        foreach (var number in numbers)
            dbContext.Receipts.Add(NewReceipt(number));

        await dbContext.SaveChangesAsync();

        var saved = await dbContext.Receipts
            .CountAsync(receipt => numbers.Contains(receipt.Number));

        Assert.Equal(3, saved);

        await transaction.RollbackAsync();
    }

    // ---------- Decimals ----------

    [SqlServerFact]
    public async Task Database_Should_Save_Receipt_Amount_With_Two_Decimals()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var receipt = NewReceipt(UniqueNumber("RCT"), 1234.56m);

        dbContext.Receipts.Add(receipt);
        await dbContext.SaveChangesAsync();

        dbContext.ChangeTracker.Clear();

        var loaded = await dbContext.Receipts
            .SingleAsync(existing => existing.Id == receipt.Id);

        Assert.Equal(1234.56m, loaded.Amount);

        await transaction.RollbackAsync();
    }

    // ---------- Real concurrency: two contexts on the same document ----------

    [SqlServerFact]
    public async Task Database_Should_Reject_A_Second_Confirm_Of_The_Same_Receipt()
    {
        var receiptId = await CommitReceiptAsync();

        try
        {
            await using var scopeA = _fixture.CreateScope();
            await using var scopeB = _fixture.CreateScope();
            var contextA = GetDbContext(scopeA);
            var contextB = GetDbContext(scopeB);

            var receiptA = await contextA.Receipts
                .SingleAsync(receipt => receipt.Id == receiptId);
            var receiptB = await contextB.Receipts
                .SingleAsync(receipt => receipt.Id == receiptId);

            receiptA.Confirm(Guid.NewGuid(), DateTime.UtcNow);
            await contextA.SaveChangesAsync();

            receiptB.Confirm(Guid.NewGuid(), DateTime.UtcNow);

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
                () => contextB.SaveChangesAsync());
        }
        finally
        {
            await DeleteReceiptAsync(receiptId);
        }
    }

    [SqlServerFact]
    public async Task Database_Should_Reject_A_Stale_Draft_Edit_Of_A_Receipt()
    {
        var receiptId = await CommitReceiptAsync();

        try
        {
            await using var scopeA = _fixture.CreateScope();
            await using var scopeB = _fixture.CreateScope();
            var contextA = GetDbContext(scopeA);
            var contextB = GetDbContext(scopeB);

            var receiptA = await contextA.Receipts
                .SingleAsync(receipt => receipt.Id == receiptId);
            var receiptB = await contextB.Receipts
                .SingleAsync(receipt => receipt.Id == receiptId);

            receiptA.UpdateDraft(
                Date, receiptA.TreasuryAccountType, receiptA.TreasuryAccountId,
                receiptA.CustomerId, 200m, "Edited by A");
            await contextA.SaveChangesAsync();

            receiptB.UpdateDraft(
                Date, receiptB.TreasuryAccountType, receiptB.TreasuryAccountId,
                receiptB.CustomerId, 300m, "Edited by B");

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
                () => contextB.SaveChangesAsync());

            // A's edit is the one that survived.
            await using var checkScope = _fixture.CreateScope();
            var stored = await GetDbContext(checkScope).Receipts
                .AsNoTracking()
                .SingleAsync(receipt => receipt.Id == receiptId);

            Assert.Equal(200m, stored.Amount);
        }
        finally
        {
            await DeleteReceiptAsync(receiptId);
        }
    }

    [SqlServerFact]
    public async Task Database_Should_Reject_A_Confirm_Of_A_Cash_Transfer_Edited_Meanwhile()
    {
        Guid transferId;

        await using (var setupScope = _fixture.CreateScope())
        {
            var setupContext = GetDbContext(setupScope);
            var transfer = NewTransfer(UniqueNumber("TRF"));

            setupContext.CashTransfers.Add(transfer);
            await setupContext.SaveChangesAsync();

            transferId = transfer.Id;
        }

        try
        {
            await using var scopeA = _fixture.CreateScope();
            await using var scopeB = _fixture.CreateScope();
            var contextA = GetDbContext(scopeA);
            var contextB = GetDbContext(scopeB);

            var transferA = await contextA.CashTransfers
                .SingleAsync(transfer => transfer.Id == transferId);
            var transferB = await contextB.CashTransfers
                .SingleAsync(transfer => transfer.Id == transferId);

            transferA.UpdateDraft(
                Date, transferA.FromCashboxId, transferA.ToCashboxId,
                75m, "Edited by A");
            await contextA.SaveChangesAsync();

            transferB.Confirm(Guid.NewGuid(), DateTime.UtcNow);

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
                () => contextB.SaveChangesAsync());
        }
        finally
        {
            await using var cleanupScope = _fixture.CreateScope();

            await GetDbContext(cleanupScope).CashTransfers
                .Where(transfer => transfer.Id == transferId)
                .ExecuteDeleteAsync();
        }
    }

    // ---------- Helpers ----------

    private static StoreXDbContext GetDbContext(AsyncServiceScope scope)
    {
        return scope.ServiceProvider.GetRequiredService<StoreXDbContext>();
    }

    private static string UniqueCode()
    {
        return "T" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
    }

    private static string UniqueNumber(string prefix)
    {
        return prefix + "-T" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
    }

    private static Receipt NewReceipt(string number, decimal amount = 100m)
    {
        return new Receipt(
            number,
            Guid.NewGuid(),
            Date,
            TreasuryAccountType.Cashbox,
            Guid.NewGuid(),
            Guid.NewGuid(),
            amount,
            "SQL Server test receipt");
    }

    private static Payment NewPayment(string number)
    {
        return new Payment(
            number,
            Guid.NewGuid(),
            Date,
            TreasuryAccountType.Cashbox,
            Guid.NewGuid(),
            Guid.NewGuid(),
            100m,
            "SQL Server test payment");
    }

    private static CashTransfer NewTransfer(string number)
    {
        return new CashTransfer(
            number,
            Date,
            Guid.NewGuid(),
            Guid.NewGuid(),
            50m,
            "SQL Server test transfer");
    }

    // Saves a draft receipt for real (no transaction) so two contexts can load it.
    private async Task<Guid> CommitReceiptAsync()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        var receipt = NewReceipt(UniqueNumber("RCT"));

        dbContext.Receipts.Add(receipt);
        await dbContext.SaveChangesAsync();

        return receipt.Id;
    }

    private async Task DeleteReceiptAsync(Guid receiptId)
    {
        await using var scope = _fixture.CreateScope();

        await GetDbContext(scope).Receipts
            .Where(receipt => receipt.Id == receiptId)
            .ExecuteDeleteAsync();
    }
}
