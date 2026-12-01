using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Tests.Infrastructure.SqlServer;
using Xunit;

namespace StoreX.Tests.Integration.SqlServer;

[Collection(SqlServerTestCollection.Name)]
public sealed class AccountingSqlServerTests
{
    private readonly SqlServerTestFixture _fixture;

    public AccountingSqlServerTests(SqlServerTestFixture fixture)
    {
        _fixture = fixture;
    }

    [SqlServerFact]
    public async Task Database_Should_Reject_Duplicate_Account_Codes()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var code = UniqueCode();

        dbContext.Accounts.Add(NewAccount(code));
        await dbContext.SaveChangesAsync();

        dbContext.Accounts.Add(NewAccount(code));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task Database_Should_Allow_Many_Accounts_Without_SystemKey_But_Reject_Duplicate_SystemKey()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        // Two accounts with no system key must both be accepted.
        dbContext.Accounts.Add(NewAccount(UniqueCode()));
        dbContext.Accounts.Add(NewAccount(UniqueCode()));
        await dbContext.SaveChangesAsync();

        // The same system key twice must be rejected.
        dbContext.Accounts.Add(
            NewAccount(UniqueCode(), SystemAccountKeys.Receivables));
        await dbContext.SaveChangesAsync();

        dbContext.Accounts.Add(
            NewAccount(UniqueCode(), SystemAccountKeys.Receivables));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task Database_Should_Save_Journal_Entry_With_Lines_And_Two_Decimals()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var (accountA, accountB, period) = await SeedAccountsAndPeriodAsync(dbContext);

        var entry = NewEntry(
            period.Id,
            new JournalLine(accountA.Id, 100.25m, 0m, description: "Debit"),
            new JournalLine(accountB.Id, 0m, 100.25m, description: "Credit"));

        dbContext.JournalEntries.Add(entry);
        await dbContext.SaveChangesAsync();

        dbContext.ChangeTracker.Clear();

        var loaded = await dbContext.JournalEntries
            .Include(e => e.Lines)
            .SingleAsync(e => e.Id == entry.Id);

        Assert.Equal(2, loaded.Lines.Count);
        Assert.Equal(100.25m, loaded.TotalDebit);
        Assert.Equal(100.25m, loaded.TotalCredit);

        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task Database_Should_Reject_Two_Entries_For_The_Same_Source()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var (accountA, accountB, period) = await SeedAccountsAndPeriodAsync(dbContext);

        var sourceId = Guid.NewGuid();

        dbContext.JournalEntries.Add(NewEntry(
            period.Id,
            sourceId,
            new JournalLine(accountA.Id, 10m, 0m),
            new JournalLine(accountB.Id, 0m, 10m)));

        await dbContext.SaveChangesAsync();

        dbContext.JournalEntries.Add(NewEntry(
            period.Id,
            sourceId,
            new JournalLine(accountA.Id, 20m, 0m),
            new JournalLine(accountB.Id, 0m, 20m)));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task Database_Should_Reject_Journal_Line_With_Unknown_Account()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var (_, _, period) = await SeedAccountsAndPeriodAsync(dbContext);

        dbContext.JournalEntries.Add(NewEntry(
            period.Id,
            new JournalLine(Guid.NewGuid(), 10m, 0m),
            new JournalLine(Guid.NewGuid(), 0m, 10m)));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task Database_Should_Reject_A_Second_Reversal_Of_The_Same_Entry()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = GetDbContext(scope);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync();

        var (accountA, accountB, period) = await SeedAccountsAndPeriodAsync(dbContext);

        var original = NewEntry(
            period.Id,
            new JournalLine(accountA.Id, 10m, 0m),
            new JournalLine(accountB.Id, 0m, 10m));

        dbContext.JournalEntries.Add(original);
        await dbContext.SaveChangesAsync();

        dbContext.JournalEntries.Add(NewReversal(
            period.Id, original.Id, accountA.Id, accountB.Id));
        await dbContext.SaveChangesAsync();

        dbContext.JournalEntries.Add(NewReversal(
            period.Id, original.Id, accountA.Id, accountB.Id));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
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

    private static Account NewAccount(string code, string? systemKey = null)
    {
        return new Account(
            code,
            "Test " + code,
            AccountType.Asset,
            true,
            null,
            systemKey);
    }

    private static async Task<(Account A, Account B, AccountingPeriod Period)>
        SeedAccountsAndPeriodAsync(StoreXDbContext dbContext)
    {
        var accountA = NewAccount(UniqueCode());
        var accountB = NewAccount(UniqueCode());

        var period = new AccountingPeriod(
            "Test period " + Guid.NewGuid().ToString("N")[..8],
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31));

        dbContext.Accounts.AddRange(accountA, accountB);
        dbContext.AccountingPeriods.Add(period);
        await dbContext.SaveChangesAsync();

        return (accountA, accountB, period);
    }

    private static JournalEntry NewEntry(
        Guid periodId,
        params JournalLine[] lines)
    {
        return NewEntry(periodId, Guid.NewGuid(), lines);
    }

    private static JournalEntry NewEntry(
        Guid periodId,
        Guid sourceId,
        params JournalLine[] lines)
    {
        return new JournalEntry(
            Guid.NewGuid(),
            new DateOnly(2026, 1, 15),
            periodId,
            "Manual",
            sourceId,
            "SQL Server test entry",
            lines);
    }

    private static JournalEntry NewReversal(
        Guid periodId,
        Guid originalId,
        Guid accountA,
        Guid accountB)
    {
        return new JournalEntry(
            Guid.NewGuid(),
            new DateOnly(2026, 1, 20),
            periodId,
            "Manual.Reversal",
            Guid.NewGuid(),
            "Reversal",
            [
                new JournalLine(accountA, 0m, 10m),
                new JournalLine(accountB, 10m, 0m)
            ],
            originalId,
            "Test reversal");
    }
}
