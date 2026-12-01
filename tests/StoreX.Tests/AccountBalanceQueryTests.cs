using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Domain;

namespace StoreX.Tests;

public class AccountBalanceQueryTests
{
    private static readonly DateOnly Jan10 = new(2026, 1, 10);
    private static readonly DateOnly Jan20 = new(2026, 1, 20);
    private static readonly DateOnly Jan31 = new(2026, 1, 31);

    [Fact]
    public async Task GetBalancesAsync_WithoutEntries_ShouldReturnZeros()
    {
        using var env = new Env();
        var account = Guid.NewGuid();

        var balances = await env.Query.GetBalancesAsync([account], Jan31);

        var balance = Assert.Single(balances);
        Assert.Equal(account, balance.AccountId);
        Assert.Equal(Jan31, balance.AsOfDate);
        Assert.Equal(0m, balance.TotalDebit);
        Assert.Equal(0m, balance.TotalCredit);
        Assert.Equal(0m, balance.Balance);
    }

    [Fact]
    public async Task GetBalancesAsync_ShouldSumDebitAndCreditOfTheAccount()
    {
        using var env = new Env();
        var cash = Guid.NewGuid();
        var other = Guid.NewGuid();

        await env.AddEntryAsync(Jan10, cash, other, 100m);
        await env.AddEntryAsync(Jan10, cash, other, 50m);
        await env.AddEntryAsync(Jan20, other, cash, 30m);

        var balances = await env.Query.GetBalancesAsync([cash], Jan31);

        var balance = Assert.Single(balances);
        Assert.Equal(150m, balance.TotalDebit);
        Assert.Equal(30m, balance.TotalCredit);
        Assert.Equal(120m, balance.Balance);
    }

    [Fact]
    public async Task GetBalancesAsync_ShouldIncludeTheAsOfDateAndExcludeLaterEntries()
    {
        using var env = new Env();
        var cash = Guid.NewGuid();
        var other = Guid.NewGuid();

        await env.AddEntryAsync(Jan10, cash, other, 100m);
        await env.AddEntryAsync(Jan20, cash, other, 40m);

        var onTheDate = await env.Query.GetBalancesAsync([cash], Jan20);
        var before = await env.Query.GetBalancesAsync([cash], new DateOnly(2026, 1, 19));

        Assert.Equal(140m, onTheDate[0].Balance);
        Assert.Equal(100m, before[0].Balance);
    }

    [Fact]
    public async Task GetBalancesAsync_ShouldKeepEachAccountSeparate()
    {
        using var env = new Env();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var counterpart = Guid.NewGuid();

        await env.AddEntryAsync(Jan10, first, counterpart, 100m);
        await env.AddEntryAsync(Jan10, counterpart, second, 70m);

        var balances = await env.Query.GetBalancesAsync([first, second], Jan31);

        Assert.Equal(2, balances.Count);
        Assert.Equal(100m, balances.Single(b => b.AccountId == first).Balance);
        Assert.Equal(-70m, balances.Single(b => b.AccountId == second).Balance);
    }

    [Fact]
    public async Task GetBalancesAsync_WithEmptyCollection_ShouldReturnEmptyList()
    {
        using var env = new Env();

        var balances = await env.Query.GetBalancesAsync([], Jan31);

        Assert.Empty(balances);
    }

    [Fact]
    public async Task GetBalancesAsync_WithEmptyId_ShouldThrow()
    {
        using var env = new Env();

        await Assert.ThrowsAsync<ArgumentException>(
            () => env.Query.GetBalancesAsync([Guid.Empty], Jan31));
    }

    [Fact]
    public async Task GetBalancesAsync_WithDuplicateIds_ShouldReturnOneResultForEach()
    {
        using var env = new Env();
        var account = Guid.NewGuid();

        var balances = await env.Query.GetBalancesAsync(
            [account, account], Jan31);

        Assert.Single(balances);
    }

    [Fact]
    public async Task GetBalancesAsync_ShouldReturnResultsInTheRequestedOrder()
    {
        using var env = new Env();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var third = Guid.NewGuid();

        var balances = await env.Query.GetBalancesAsync(
            [third, first, second], Jan31);

        Assert.Equal(
            new[] { third, first, second },
            balances.Select(balance => balance.AccountId).ToArray());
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
            Query = new AccountBalanceQuery(Context);
        }

        public StoreXDbContext Context { get; }
        public AccountBalanceQuery Query { get; }

        // A balanced entry: debit one account, credit the other.
        public async Task AddEntryAsync(
            DateOnly date,
            Guid debitAccountId,
            Guid creditAccountId,
            decimal amount)
        {
            var entry = new JournalEntry(
                Guid.NewGuid(),
                date,
                Guid.NewGuid(),
                "Test",
                Guid.NewGuid(),
                "Test entry",
                new List<JournalLine>
                {
                    new(debitAccountId, amount, 0m),
                    new(creditAccountId, 0m, amount)
                });

            Context.JournalEntries.Add(entry);
            await Context.SaveChangesAsync();
        }

        public void Dispose() => Context.Dispose();
    }
}
