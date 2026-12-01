using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;

namespace StoreX.Tests;

public class PartyLedgerQueryTests
{
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly Guid OtherCustomerId = Guid.NewGuid();

    private static readonly DateOnly Jan4 = new(2026, 1, 4);
    private static readonly DateOnly Jan5 = new(2026, 1, 5);
    private static readonly DateOnly Jan10 = new(2026, 1, 10);
    private static readonly DateOnly Jan20 = new(2026, 1, 20);
    private static readonly DateOnly Jan31 = new(2026, 1, 31);
    private static readonly DateOnly Feb10 = new(2026, 2, 10);
    private static readonly DateOnly Feb28 = new(2026, 2, 28);

    // ---------- Balance ----------

    [Fact]
    public async Task GetBalanceAsync_WithoutMovements_ShouldBeZero()
    {
        using var context = CreateContext();
        var query = new PartyLedgerQuery(context);

        var result = await query.GetBalanceAsync(
            PartyType.Customer, CustomerId, Feb28);

        Assert.Equal(0m, result.TotalDebit);
        Assert.Equal(0m, result.TotalCredit);
        Assert.Equal(0m, result.Balance);
        Assert.Equal(Feb28, result.AsOfDate);
    }

    [Fact]
    public async Task GetBalanceAsync_ShouldCountOnlyThatParty()
    {
        using var context = CreateContext();

        await AddEntryAsync(context, Jan5, 100m, 0m, PartyType.Customer, CustomerId);
        await AddEntryAsync(context, Jan5, 40m, 0m, PartyType.Customer, OtherCustomerId);

        // Same id but another party type is a different party.
        await AddEntryAsync(context, Jan5, 0m, 70m, PartyType.Supplier, CustomerId);

        var query = new PartyLedgerQuery(context);

        var customer = await query.GetBalanceAsync(
            PartyType.Customer, CustomerId, Feb28);
        var supplier = await query.GetBalanceAsync(
            PartyType.Supplier, CustomerId, Feb28);

        Assert.Equal(100m, customer.Balance);
        Assert.Equal(-70m, supplier.Balance);
    }

    [Fact]
    public async Task GetBalanceAsync_ShouldIncludeTheAsOfDateAndExcludeLaterDates()
    {
        using var context = CreateContext();

        await AddEntryAsync(context, Jan5, 100m, 0m, PartyType.Customer, CustomerId);
        await AddEntryAsync(context, Jan20, 50m, 0m, PartyType.Customer, CustomerId);

        var query = new PartyLedgerQuery(context);

        var beforeFirst = await query.GetBalanceAsync(
            PartyType.Customer, CustomerId, Jan4);
        var onFirst = await query.GetBalanceAsync(
            PartyType.Customer, CustomerId, Jan5);
        var afterBoth = await query.GetBalanceAsync(
            PartyType.Customer, CustomerId, Jan31);

        Assert.Equal(0m, beforeFirst.Balance);
        Assert.Equal(100m, onFirst.Balance);
        Assert.Equal(150m, afterBoth.Balance);
    }

    [Fact]
    public async Task GetBalanceAsync_ShouldIgnoreLinesWithoutParty()
    {
        using var context = CreateContext();

        // The balancing line of every entry has no party.
        await AddEntryAsync(context, Jan5, 100m, 0m, PartyType.Customer, CustomerId);
        await AddEntryAsync(context, Jan5, 500m, 0m, null, null);

        var query = new PartyLedgerQuery(context);

        var result = await query.GetBalanceAsync(
            PartyType.Customer, CustomerId, Feb28);

        Assert.Equal(100m, result.TotalDebit);
        Assert.Equal(0m, result.TotalCredit);
    }

    [Fact]
    public async Task GetBalanceAsync_SupplierWeOwe_ShouldBeNegative()
    {
        using var context = CreateContext();

        await AddEntryAsync(context, Jan5, 0m, 300m, PartyType.Supplier, CustomerId);
        await AddEntryAsync(context, Jan20, 100m, 0m, PartyType.Supplier, CustomerId);

        var query = new PartyLedgerQuery(context);

        var result = await query.GetBalanceAsync(
            PartyType.Supplier, CustomerId, Feb28);

        Assert.Equal(100m, result.TotalDebit);
        Assert.Equal(300m, result.TotalCredit);
        Assert.Equal(-200m, result.Balance);
    }

    [Fact]
    public async Task GetBalanceAsync_ReversedEntry_ShouldCancelOutOnceReversalIsDated()
    {
        using var context = CreateContext();

        var originalId = await AddEntryAsync(
            context, Jan10, 100m, 0m, PartyType.Customer, CustomerId);

        await AddEntryAsync(
            context, Feb10, 0m, 100m, PartyType.Customer, CustomerId,
            reversalOf: originalId);

        var query = new PartyLedgerQuery(context);

        var beforeReversal = await query.GetBalanceAsync(
            PartyType.Customer, CustomerId, Jan31);
        var afterReversal = await query.GetBalanceAsync(
            PartyType.Customer, CustomerId, Feb28);

        Assert.Equal(100m, beforeReversal.Balance);
        Assert.Equal(0m, afterReversal.Balance);
        Assert.Equal(100m, afterReversal.TotalDebit);
        Assert.Equal(100m, afterReversal.TotalCredit);
    }

    // ---------- Statement ----------

    [Fact]
    public async Task GetStatementAsync_ShouldReturnRunningBalanceAndClosingBalance()
    {
        using var context = CreateContext();

        await AddEntryAsync(context, Jan5, 100m, 0m, PartyType.Customer, CustomerId);
        await AddEntryAsync(context, Jan20, 0m, 30m, PartyType.Customer, CustomerId);
        await AddEntryAsync(context, Feb10, 50m, 0m, PartyType.Customer, CustomerId);

        var query = new PartyLedgerQuery(context);

        var result = await query.GetStatementAsync(
            PartyType.Customer, CustomerId, new DateOnly(2026, 1, 1), Feb28);

        Assert.Equal(0m, result.OpeningBalance);
        Assert.Equal(3, result.Lines.Count);
        Assert.Equal(new[] { 100m, 70m, 120m },
            result.Lines.Select(line => line.RunningBalance).ToArray());
        Assert.Equal(new[] { Jan5, Jan20, Feb10 },
            result.Lines.Select(line => line.EntryDate).ToArray());
        Assert.Equal(120m, result.ClosingBalance);
    }

    [Fact]
    public async Task GetStatementAsync_ShouldStartFromTheOpeningBalance()
    {
        using var context = CreateContext();

        await AddEntryAsync(context, Jan5, 100m, 0m, PartyType.Customer, CustomerId);
        await AddEntryAsync(context, Jan20, 0m, 30m, PartyType.Customer, CustomerId);
        await AddEntryAsync(context, Feb10, 50m, 0m, PartyType.Customer, CustomerId);

        var query = new PartyLedgerQuery(context);

        var result = await query.GetStatementAsync(
            PartyType.Customer, CustomerId, Jan10, Jan31);

        Assert.Equal(100m, result.OpeningBalance);

        var line = Assert.Single(result.Lines);
        Assert.Equal(Jan20, line.EntryDate);
        Assert.Equal(30m, line.Credit);
        Assert.Equal(70m, line.RunningBalance);

        Assert.Equal(70m, result.ClosingBalance);
    }

    [Fact]
    public async Task GetStatementAsync_ShouldIncludeBothBoundaryDates()
    {
        using var context = CreateContext();

        await AddEntryAsync(context, Jan5, 100m, 0m, PartyType.Customer, CustomerId);
        await AddEntryAsync(context, Jan20, 0m, 30m, PartyType.Customer, CustomerId);
        await AddEntryAsync(context, Feb10, 50m, 0m, PartyType.Customer, CustomerId);

        var query = new PartyLedgerQuery(context);

        var result = await query.GetStatementAsync(
            PartyType.Customer, CustomerId, Jan5, Jan20);

        Assert.Equal(0m, result.OpeningBalance);
        Assert.Equal(2, result.Lines.Count);
        Assert.Equal(70m, result.ClosingBalance);
    }

    [Fact]
    public async Task GetStatementAsync_ShouldMarkReversalLines()
    {
        using var context = CreateContext();

        var originalId = await AddEntryAsync(
            context, Jan10, 100m, 0m, PartyType.Customer, CustomerId);

        var reversalId = await AddEntryAsync(
            context, Feb10, 0m, 100m, PartyType.Customer, CustomerId,
            reversalOf: originalId);

        var query = new PartyLedgerQuery(context);

        var result = await query.GetStatementAsync(
            PartyType.Customer, CustomerId, new DateOnly(2026, 1, 1), Feb28);

        Assert.Equal(2, result.Lines.Count);

        Assert.Equal(originalId, result.Lines[0].JournalEntryId);
        Assert.False(result.Lines[0].IsReversal);

        Assert.Equal(reversalId, result.Lines[1].JournalEntryId);
        Assert.True(result.Lines[1].IsReversal);
        Assert.Equal("JournalReversal", result.Lines[1].SourceType);

        Assert.Equal(0m, result.ClosingBalance);
    }

    [Fact]
    public async Task GetStatementAsync_WithoutMovements_ShouldKeepOpeningAsClosing()
    {
        using var context = CreateContext();

        await AddEntryAsync(context, Jan5, 100m, 0m, PartyType.Customer, CustomerId);

        var query = new PartyLedgerQuery(context);

        var result = await query.GetStatementAsync(
            PartyType.Customer, CustomerId, Jan20, Jan31);

        Assert.Equal(100m, result.OpeningBalance);
        Assert.Empty(result.Lines);
        Assert.Equal(100m, result.ClosingBalance);
    }

    // ---------- Invalid input ----------

    [Fact]
    public async Task Queries_WithInvalidInput_ShouldThrow()
    {
        using var context = CreateContext();
        var query = new PartyLedgerQuery(context);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            query.GetBalanceAsync(PartyType.Customer, Guid.Empty, Jan31));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            query.GetBalanceAsync((PartyType)99, CustomerId, Jan31));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            query.GetStatementAsync(PartyType.Customer, CustomerId, Jan31, Jan5));
    }

    // ---------- Helpers ----------

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new StoreXDbContext(options);
    }

    // Saves an entry with one party line (debit/credit as given) and one
    // balancing line without a party.
    private static async Task<Guid> AddEntryAsync(
        StoreXDbContext context,
        DateOnly date,
        decimal debit,
        decimal credit,
        PartyType? partyType,
        Guid? partyId,
        Guid? reversalOf = null)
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
                    Guid.NewGuid(), debit, credit, partyType, partyId, null),
                new JournalLine(
                    Guid.NewGuid(), credit, debit, null, null, null)
            },
            reversalOf,
            reversalOf is null ? null : "Test reversal");

        context.JournalEntries.Add(entry);
        await context.SaveChangesAsync();

        return entry.Id;
    }
}