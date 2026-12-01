using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Modules.Treasury.Application;
using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Tests;

public class TreasuryBalanceQueryTests
{
    private static readonly DateOnly Jan10 = new(2026, 1, 10);
    private static readonly DateOnly Jan20 = new(2026, 1, 20);
    private static readonly DateOnly Jan31 = new(2026, 1, 31);

    // ---------- Cashbox ----------

    [Fact]
    public async Task GetCashboxBalanceAsync_AfterMoneyIn_ShouldBePositive()
    {
        using var env = new Env();
        await env.PostAsync(Jan10, env.CashAccountA.Id, env.Counterpart.Id, 250m);

        var result = await env.Query.GetCashboxBalanceAsync(env.CashboxA.Id, Jan31);

        Assert.True(result.IsSuccess, result.Error.Description);

        var balance = result.Value!;
        Assert.Equal(env.CashboxA.Id, balance.TreasuryAccountId);
        Assert.Equal(TreasuryAccountType.Cashbox, balance.TreasuryAccountType);
        Assert.Equal("CB-A", balance.Code);
        Assert.Equal(env.BranchA.Id, balance.BranchId);
        Assert.Equal(env.CashAccountA.Id, balance.AccountId);
        Assert.Equal(250m, balance.TotalDebit);
        Assert.Equal(0m, balance.TotalCredit);
        Assert.Equal(250m, balance.Balance);
    }

    [Fact]
    public async Task GetCashboxBalanceAsync_AfterMoneyOut_ShouldBeNegative()
    {
        using var env = new Env();
        await env.PostAsync(Jan10, env.Counterpart.Id, env.CashAccountA.Id, 90m);

        var result = await env.Query.GetCashboxBalanceAsync(env.CashboxA.Id, Jan31);

        Assert.Equal(-90m, result.Value!.Balance);
    }

    [Fact]
    public async Task GetCashboxBalanceAsync_ShouldRespectTheAsOfDate()
    {
        using var env = new Env();
        await env.PostAsync(Jan10, env.CashAccountA.Id, env.Counterpart.Id, 100m);
        await env.PostAsync(Jan20, env.CashAccountA.Id, env.Counterpart.Id, 40m);

        var early = await env.Query.GetCashboxBalanceAsync(env.CashboxA.Id, Jan10);
        var late = await env.Query.GetCashboxBalanceAsync(env.CashboxA.Id, Jan31);

        Assert.Equal(100m, early.Value!.Balance);
        Assert.Equal(140m, late.Value!.Balance);
    }

    [Fact]
    public async Task GetCashboxBalanceAsync_WithoutEntries_ShouldBeZero()
    {
        using var env = new Env();

        var result = await env.Query.GetCashboxBalanceAsync(env.CashboxB.Id, Jan31);

        Assert.True(result.IsSuccess);
        Assert.Equal(0m, result.Value!.Balance);
    }

    [Fact]
    public async Task GetCashboxBalanceAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = new Env();

        var result = await env.Query.GetCashboxBalanceAsync(Guid.NewGuid(), Jan31);

        Assert.True(result.IsFailure);
        Assert.Equal(TreasuryErrors.CashboxNotFoundCode, result.Error.Code);
    }

    // ---------- Bank account ----------

    [Fact]
    public async Task GetBankAccountBalanceAsync_ShouldReadTheBankLedgerAccount()
    {
        using var env = new Env();
        await env.PostAsync(Jan10, env.BankLedger.Id, env.Counterpart.Id, 500m);

        var result = await env.Query.GetBankAccountBalanceAsync(env.Bank.Id, Jan31);

        Assert.True(result.IsSuccess, result.Error.Description);

        var balance = result.Value!;
        Assert.Equal(TreasuryAccountType.BankAccount, balance.TreasuryAccountType);
        Assert.Equal("BA-001", balance.Code);
        Assert.Null(balance.BranchId);
        Assert.Equal(500m, balance.Balance);
    }

    [Fact]
    public async Task GetBankAccountBalanceAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = new Env();

        var result = await env.Query.GetBankAccountBalanceAsync(Guid.NewGuid(), Jan31);

        Assert.True(result.IsFailure);
        Assert.Equal(TreasuryErrors.BankAccountNotFoundCode, result.Error.Code);
    }

    // ---------- List ----------

    [Fact]
    public async Task GetAllAsync_ShouldReturnEveryCashboxAndBankAccountWithItsBalance()
    {
        using var env = new Env();
        await env.PostAsync(Jan10, env.CashAccountA.Id, env.Counterpart.Id, 100m);
        await env.PostAsync(Jan10, env.CashAccountB.Id, env.Counterpart.Id, 30m);
        await env.PostAsync(Jan10, env.BankLedger.Id, env.Counterpart.Id, 700m);

        var all = await env.Query.GetAllAsync(Jan31);

        Assert.Equal(3, all.Count);
        Assert.Equal(100m, all.Single(b => b.TreasuryAccountId == env.CashboxA.Id).Balance);
        Assert.Equal(30m, all.Single(b => b.TreasuryAccountId == env.CashboxB.Id).Balance);
        Assert.Equal(700m, all.Single(b => b.TreasuryAccountId == env.Bank.Id).Balance);
    }

    [Fact]
    public async Task GetAllAsync_ShouldListCashboxesFirstThenBankAccounts()
    {
        using var env = new Env();

        var all = await env.Query.GetAllAsync(Jan31);

        Assert.Equal(
            new[]
            {
                TreasuryAccountType.Cashbox,
                TreasuryAccountType.Cashbox,
                TreasuryAccountType.BankAccount
            },
            all.Select(b => b.TreasuryAccountType).ToArray());
        Assert.Equal(
            new[] { "CB-A", "CB-B", "BA-001" },
            all.Select(b => b.Code).ToArray());
    }

    [Fact]
    public async Task GetAllAsync_ShouldFilterByType()
    {
        using var env = new Env();

        var cashboxes = await env.Query.GetAllAsync(
            Jan31, TreasuryAccountType.Cashbox);
        var banks = await env.Query.GetAllAsync(
            Jan31, TreasuryAccountType.BankAccount);

        Assert.Equal(2, cashboxes.Count);
        Assert.All(cashboxes, b => Assert.Equal(TreasuryAccountType.Cashbox, b.TreasuryAccountType));
        Assert.Equal(env.Bank.Id, Assert.Single(banks).TreasuryAccountId);
    }

    [Fact]
    public async Task GetAllAsync_ShouldFilterByActiveState()
    {
        using var env = new Env();

        env.CashboxB.SetActive(false);
        await env.Context.SaveChangesAsync();

        var active = await env.Query.GetAllAsync(Jan31, isActive: true);
        var inactive = await env.Query.GetAllAsync(Jan31, isActive: false);

        Assert.Equal(2, active.Count);
        Assert.DoesNotContain(active, b => b.TreasuryAccountId == env.CashboxB.Id);
        Assert.Equal(env.CashboxB.Id, Assert.Single(inactive).TreasuryAccountId);
    }

    // ---------- Helpers ----------

    private sealed class Env : IDisposable
    {
        public Env()
        {
            var options = new DbContextOptionsBuilder<StoreXDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            Context = new StoreXDbContext(options);

            BranchA = Branches.Add();
            BranchB = Branches.Add();

            CashAccountA = new Account("1100", "Cash A", AccountType.Asset, true);
            CashAccountB = new Account("1101", "Cash B", AccountType.Asset, true);
            BankLedger = new Account("1110", "Bank", AccountType.Asset, true);
            Counterpart = new Account("1200", "Counterpart", AccountType.Asset, true);
            Context.Accounts.AddRange(CashAccountA, CashAccountB, BankLedger, Counterpart);

            Context.AccountingPeriods.Add(new AccountingPeriod(
                "Year 2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));

            CashboxA = new Cashbox("CB-A", "Cashbox A", BranchA.Id, CashAccountA.Id);
            CashboxB = new Cashbox("CB-B", "Cashbox B", BranchB.Id, CashAccountB.Id);
            Bank = new BankAccount("BA-001", "Main bank", "Test Bank", "123456", BankLedger.Id);
            Context.Cashboxes.AddRange(CashboxA, CashboxB);
            Context.BankAccounts.Add(Bank);

            Context.SaveChanges();

            Posting = new PostingService(Context, Clock, Branches);
            Query = new TreasuryBalanceQuery(Context, new AccountBalanceQuery(Context));
        }

        public StoreXDbContext Context { get; }
        public TreasuryFakeClock Clock { get; } = new();
        public TreasuryFakeBranchLookup Branches { get; } = new();

        public StoreX.Api.Modules.Organization.Contracts.BranchLookupResponse BranchA { get; }
        public StoreX.Api.Modules.Organization.Contracts.BranchLookupResponse BranchB { get; }
        public Account CashAccountA { get; }
        public Account CashAccountB { get; }
        public Account BankLedger { get; }
        public Account Counterpart { get; }
        public Cashbox CashboxA { get; }
        public Cashbox CashboxB { get; }
        public BankAccount Bank { get; }

        public PostingService Posting { get; }
        public TreasuryBalanceQuery Query { get; }

        // Posts a balanced entry through the real posting service.
        public async Task PostAsync(
            DateOnly date,
            Guid debitAccountId,
            Guid creditAccountId,
            decimal amount)
        {
            var result = await Posting.PostAsync(new PostJournalEntryRequest(
                BranchA.Id,
                date,
                "Test",
                Guid.NewGuid(),
                "Test entry",
                new List<PostJournalLineRequest>
                {
                    new(debitAccountId, amount, 0m),
                    new(creditAccountId, 0m, amount)
                }));

            Assert.True(result.IsSuccess, result.Error.Description);

            await Context.SaveChangesAsync();
        }

        public void Dispose() => Context.Dispose();
    }
}
