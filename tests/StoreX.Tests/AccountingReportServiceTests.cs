using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;

namespace StoreX.Tests;

public class AccountingReportServiceTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Jan5 = new(2026, 1, 5);
    private static readonly DateOnly Jan10 = new(2026, 1, 10);
    private static readonly DateOnly Jan20 = new(2026, 1, 20);
    private static readonly DateOnly Jan31 = new(2026, 1, 31);
    private static readonly DateOnly Feb1 = new(2026, 2, 1);
    private static readonly DateOnly Feb10 = new(2026, 2, 10);
    private static readonly DateOnly Feb28 = new(2026, 2, 28);

    // ---------- Trial balance ----------

    [Fact]
    public async Task TrialBalance_ShouldBalanceDebitAndCredit()
    {
        using var context = CreateContext();
        var accounts = await SeedAccountsAsync(context);

        await AddEntryAsync(context, Jan5, accounts.Cash, accounts.Sales, 100m);
        await AddEntryAsync(context, Jan20, accounts.Cash, accounts.Capital, 50m);

        var service = new AccountingReportService(context);

        var result = await service.GetTrialBalanceAsync(Jan1, Jan31);

        Assert.True(result.IsSuccess, result.Error.Description);

        var report = result.Value!;

        Assert.Equal(3, report.Lines.Count);
        Assert.Equal(150m, report.TotalPeriodDebit);
        Assert.Equal(150m, report.TotalPeriodCredit);
        Assert.Equal(0m, report.TotalOpeningBalance);
        Assert.Equal(0m, report.TotalClosingBalance);

        var cash = report.Lines.Single(line => line.Code == "1100");
        Assert.Equal(150m, cash.PeriodDebit);
        Assert.Equal(0m, cash.PeriodCredit);
        Assert.Equal(150m, cash.ClosingBalance);

        var sales = report.Lines.Single(line => line.Code == "4100");
        Assert.Equal(100m, sales.PeriodCredit);
        Assert.Equal(-100m, sales.ClosingBalance);
    }

    [Fact]
    public async Task TrialBalance_ShouldSplitOpeningBalanceFromPeriodMovements()
    {
        using var context = CreateContext();
        var accounts = await SeedAccountsAsync(context);

        await AddEntryAsync(context, Jan5, accounts.Cash, accounts.Sales, 100m);
        await AddEntryAsync(context, Feb10, accounts.Cash, accounts.Sales, 30m);

        var service = new AccountingReportService(context);

        var result = await service.GetTrialBalanceAsync(Feb1, Feb28);

        var cash = result.Value!.Lines.Single(line => line.Code == "1100");

        Assert.Equal(100m, cash.OpeningBalance);
        Assert.Equal(30m, cash.PeriodDebit);
        Assert.Equal(130m, cash.ClosingBalance);
    }

    [Fact]
    public async Task TrialBalance_ShouldIgnoreEntriesAfterTheEndDate()
    {
        using var context = CreateContext();
        var accounts = await SeedAccountsAsync(context);

        await AddEntryAsync(context, Jan5, accounts.Cash, accounts.Sales, 100m);
        await AddEntryAsync(context, Feb10, accounts.Cash, accounts.Sales, 999m);

        var service = new AccountingReportService(context);

        var result = await service.GetTrialBalanceAsync(Jan1, Jan31);

        Assert.Equal(100m, result.Value!.TotalPeriodDebit);
    }

    [Fact]
    public async Task TrialBalance_ShouldOmitAccountsWithoutMovements()
    {
        using var context = CreateContext();
        var accounts = await SeedAccountsAsync(context);

        await AddEntryAsync(context, Jan5, accounts.Cash, accounts.Sales, 100m);

        var service = new AccountingReportService(context);

        var result = await service.GetTrialBalanceAsync(Jan1, Jan31);

        Assert.DoesNotContain(
            result.Value!.Lines, line => line.Code == "3100");
    }

    [Fact]
    public async Task TrialBalance_WithReversal_ShouldNetToZeroBalances()
    {
        using var context = CreateContext();
        var accounts = await SeedAccountsAsync(context);

        var originalId = await AddEntryAsync(
            context, Jan10, accounts.Cash, accounts.Sales, 100m);

        await AddEntryAsync(
            context, Feb10, accounts.Sales, accounts.Cash, 100m,
            reversalOf: originalId);

        var service = new AccountingReportService(context);

        var result = await service.GetTrialBalanceAsync(Jan1, Feb28);

        var report = result.Value!;

        Assert.Equal(200m, report.TotalPeriodDebit);
        Assert.Equal(200m, report.TotalPeriodCredit);
        Assert.All(report.Lines, line => Assert.Equal(0m, line.ClosingBalance));
    }

    [Fact]
    public async Task TrialBalance_ShouldBeOrderedByAccountCode()
    {
        using var context = CreateContext();
        var accounts = await SeedAccountsAsync(context);

        await AddEntryAsync(context, Jan5, accounts.Cash, accounts.Sales, 100m);
        await AddEntryAsync(context, Jan5, accounts.Cash, accounts.Capital, 50m);

        var service = new AccountingReportService(context);

        var result = await service.GetTrialBalanceAsync(Jan1, Jan31);

        Assert.Equal(
            new[] { "1100", "3100", "4100" },
            result.Value!.Lines.Select(line => line.Code).ToArray());
    }

    [Fact]
    public async Task TrialBalance_WithoutEntries_ShouldBeEmptyAndZero()
    {
        using var context = CreateContext();
        await SeedAccountsAsync(context);

        var service = new AccountingReportService(context);

        var result = await service.GetTrialBalanceAsync(Jan1, Jan31);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.Lines);
        Assert.Equal(0m, result.Value.TotalPeriodDebit);
        Assert.Equal(0m, result.Value.TotalPeriodCredit);
    }

    [Fact]
    public async Task TrialBalance_WithStartAfterEnd_ShouldFailValidation()
    {
        using var context = CreateContext();
        var service = new AccountingReportService(context);

        var result = await service.GetTrialBalanceAsync(Jan31, Jan1);

        Assert.True(result.IsFailure);
        Assert.Equal(ReportErrors.ValidationCode, result.Error.Code);
    }

    // ---------- Account statement ----------

    [Fact]
    public async Task AccountStatement_ShouldReturnOpeningRunningAndClosingBalance()
    {
        using var context = CreateContext();
        var accounts = await SeedAccountsAsync(context);

        await AddEntryAsync(context, Jan5, accounts.Cash, accounts.Sales, 100m);
        await AddEntryAsync(context, Jan20, accounts.Capital, accounts.Cash, 30m);
        await AddEntryAsync(context, Feb10, accounts.Cash, accounts.Sales, 50m);

        // An entry that never touches the cash account.
        await AddEntryAsync(context, Jan20, accounts.Capital, accounts.Sales, 777m);

        var service = new AccountingReportService(context);

        var result = await service.GetAccountStatementAsync(
            accounts.Cash.Id, Jan10, Feb28);

        Assert.True(result.IsSuccess, result.Error.Description);

        var statement = result.Value!;

        Assert.Equal("1100", statement.Code);
        Assert.Equal(100m, statement.OpeningBalance);
        Assert.Equal(2, statement.Lines.Count);
        Assert.Equal(
            new[] { Jan20, Feb10 },
            statement.Lines.Select(line => line.EntryDate).ToArray());
        Assert.Equal(
            new[] { 70m, 120m },
            statement.Lines.Select(line => line.RunningBalance).ToArray());
        Assert.Equal(120m, statement.ClosingBalance);
    }

    [Fact]
    public async Task AccountStatement_ShouldMarkReversalsAndKeepPartyData()
    {
        using var context = CreateContext();
        var accounts = await SeedAccountsAsync(context);
        var customerId = Guid.NewGuid();

        var originalId = await AddEntryAsync(
            context, Jan10, accounts.Cash, accounts.Sales, 100m,
            partyType: PartyType.Customer, partyId: customerId);

        var reversalId = await AddEntryAsync(
            context, Feb10, accounts.Sales, accounts.Cash, 100m,
            reversalOf: originalId,
            partyType: PartyType.Customer, partyId: customerId);

        var service = new AccountingReportService(context);

        var result = await service.GetAccountStatementAsync(
            accounts.Cash.Id, Jan1, Feb28);

        var statement = result.Value!;

        Assert.Equal(2, statement.Lines.Count);

        Assert.Equal(originalId, statement.Lines[0].JournalEntryId);
        Assert.False(statement.Lines[0].IsReversal);
        Assert.Equal("Customer", statement.Lines[0].PartyType);
        Assert.Equal(customerId, statement.Lines[0].PartyId);

        Assert.Equal(reversalId, statement.Lines[1].JournalEntryId);
        Assert.True(statement.Lines[1].IsReversal);

        Assert.Equal(0m, statement.ClosingBalance);
    }

    [Fact]
    public async Task AccountStatement_ForUnknownAccount_ShouldReturnNotFound()
    {
        using var context = CreateContext();
        var service = new AccountingReportService(context);

        var result = await service.GetAccountStatementAsync(
            Guid.NewGuid(), Jan1, Jan31);

        Assert.True(result.IsFailure);
        Assert.Equal(AccountErrors.NotFoundCode, result.Error.Code);
    }

    [Fact]
    public async Task AccountStatement_WithStartAfterEnd_ShouldFailValidation()
    {
        using var context = CreateContext();
        var accounts = await SeedAccountsAsync(context);
        var service = new AccountingReportService(context);

        var result = await service.GetAccountStatementAsync(
            accounts.Cash.Id, Jan31, Jan1);

        Assert.True(result.IsFailure);
        Assert.Equal(ReportErrors.ValidationCode, result.Error.Code);
    }

    // ---------- Helpers ----------

    private sealed record Accounts(
        Account Cash,
        Account Capital,
        Account Sales);

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new StoreXDbContext(options);
    }

    private static async Task<Accounts> SeedAccountsAsync(StoreXDbContext context)
    {
        var cash = new Account("1100", "Cash", AccountType.Asset, true);
        var capital = new Account("3100", "Capital", AccountType.Equity, true);
        var sales = new Account("4100", "Sales", AccountType.Revenue, true);

        context.Accounts.AddRange(cash, capital, sales);
        await context.SaveChangesAsync();

        return new Accounts(cash, capital, sales);
    }

    // Saves a balanced entry: debit one account, credit another.
    private static async Task<Guid> AddEntryAsync(
        StoreXDbContext context,
        DateOnly date,
        Account debitAccount,
        Account creditAccount,
        decimal amount,
        Guid? reversalOf = null,
        PartyType? partyType = null,
        Guid? partyId = null)
    {
        var entry = new JournalEntry(
            Guid.NewGuid(),
            date,
            Guid.NewGuid(),
            reversalOf is null ? "Manual" : "JournalReversal",
            reversalOf ?? Guid.NewGuid(),
            "Test entry",
            new[]
            {
                new JournalLine(
                    debitAccount.Id, amount, 0m, partyType, partyId, null),
                new JournalLine(
                    creditAccount.Id, 0m, amount, null, null, null)
            },
            reversalOf,
            reversalOf is null ? null : "Test reversal");

        context.JournalEntries.Add(entry);
        await context.SaveChangesAsync();

        return entry.Id;
    }
}
