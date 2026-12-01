using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;

namespace StoreX.Tests;

public class JournalPersistenceTests
{
    [Fact]
    public async Task SavedEntry_ShouldBeLoadedWithItsLinesInOrder()
    {
        var options = CreateOptions();
        var entry = CreateEntry(
            new JournalLine(Guid.NewGuid(), 100.25m, 0m, description: "Debit side"),
            new JournalLine(Guid.NewGuid(), 0m, 100.25m, description: "Credit side"));

        await using (var writeContext = new StoreXDbContext(options))
        {
            writeContext.JournalEntries.Add(entry);
            await writeContext.SaveChangesAsync();
        }

        await using var readContext = new StoreXDbContext(options);

        var loaded = await readContext.JournalEntries
            .Include(e => e.Lines)
            .SingleAsync(e => e.Id == entry.Id);

        var lines = loaded.Lines.OrderBy(line => line.LineNumber).ToList();

        Assert.Equal(2, lines.Count);
        Assert.Equal(1, lines[0].LineNumber);
        Assert.Equal(100.25m, lines[0].Debit);
        Assert.Equal("Debit side", lines[0].Description);
        Assert.Equal(2, lines[1].LineNumber);
        Assert.Equal(100.25m, lines[1].Credit);
        Assert.All(lines, line => Assert.Equal(entry.Id, line.JournalEntryId));
        Assert.Equal(100.25m, loaded.TotalDebit);
        Assert.Equal(100.25m, loaded.TotalCredit);
    }

    [Fact]
    public async Task SavedLines_ShouldBeQueryableByParty()
    {
        var options = CreateOptions();
        var customerId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();

        var entry = CreateEntry(
            new JournalLine(
                Guid.NewGuid(), 50m, 0m,
                partyType: PartyType.Customer,
                partyId: customerId),
            new JournalLine(
                Guid.NewGuid(), 0m, 50m,
                partyType: PartyType.Supplier,
                partyId: supplierId));

        await using (var writeContext = new StoreXDbContext(options))
        {
            writeContext.JournalEntries.Add(entry);
            await writeContext.SaveChangesAsync();
        }

        await using var readContext = new StoreXDbContext(options);

        var customerLines = await readContext.JournalLines
            .Where(line =>
                line.PartyType == PartyType.Customer &&
                line.PartyId == customerId)
            .ToListAsync();

        var customerLine = Assert.Single(customerLines);
        Assert.Equal(50m, customerLine.Debit);
    }

    [Fact]
    public async Task SavedReversalEntry_ShouldKeepLinkToOriginalEntry()
    {
        var options = CreateOptions();
        var original = CreateEntry(
            new JournalLine(Guid.NewGuid(), 10m, 0m),
            new JournalLine(Guid.NewGuid(), 0m, 10m));

        var reversal = new JournalEntry(
            original.BranchId,
            new DateOnly(2026, 1, 20),
            original.AccountingPeriodId,
            "Reversal",
            Guid.NewGuid(),
            "Reversal of entry",
            [
                new JournalLine(Guid.NewGuid(), 0m, 10m),
                new JournalLine(Guid.NewGuid(), 10m, 0m)
            ],
            original.Id,
            "Entered by mistake");

        await using (var writeContext = new StoreXDbContext(options))
        {
            writeContext.JournalEntries.AddRange(original, reversal);
            await writeContext.SaveChangesAsync();
        }

        await using var readContext = new StoreXDbContext(options);

        var loaded = await readContext.JournalEntries
            .SingleAsync(e => e.Id == reversal.Id);

        Assert.Equal(original.Id, loaded.ReversalOfEntryId);
        Assert.Equal("Entered by mistake", loaded.ReversalReason);
    }

    [Fact]
    public void Model_ShouldHaveUniqueIndexOnSourceTypeAndSourceId()
    {
        using var context = new StoreXDbContext(CreateOptions());

        var entityType = context.Model.FindEntityType(typeof(JournalEntry))!;

        var index = entityType.GetIndexes().Single(candidate =>
            candidate.Properties.Select(property => property.Name)
                .SequenceEqual(new[] { "SourceType", "SourceId" }));

        Assert.True(index.IsUnique);
    }

    [Fact]
    public void Model_ShouldHaveUniqueIndexOnReversalOfEntryId()
    {
        using var context = new StoreXDbContext(CreateOptions());

        var entityType = context.Model.FindEntityType(typeof(JournalEntry))!;

        var index = entityType.GetIndexes().Single(candidate =>
            candidate.Properties.Select(property => property.Name)
                .SequenceEqual(new[] { "ReversalOfEntryId" }));

        Assert.True(index.IsUnique);
    }

    [Fact]
    public void Model_ShouldHaveUniqueIndexOnEntryAndLineNumber()
    {
        using var context = new StoreXDbContext(CreateOptions());

        var entityType = context.Model.FindEntityType(typeof(JournalLine))!;

        var index = entityType.GetIndexes().Single(candidate =>
            candidate.Properties.Select(property => property.Name)
                .SequenceEqual(new[] { "JournalEntryId", "LineNumber" }));

        Assert.True(index.IsUnique);
    }

    [Fact]
    public void Model_ShouldNotMapComputedTotals()
    {
        using var context = new StoreXDbContext(CreateOptions());

        var entityType = context.Model.FindEntityType(typeof(JournalEntry))!;

        Assert.Null(entityType.FindProperty("TotalDebit"));
        Assert.Null(entityType.FindProperty("TotalCredit"));
    }

    // ---------- Helpers ----------

    private static DbContextOptions<StoreXDbContext> CreateOptions()
    {
        return new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
    }

    private static JournalEntry CreateEntry(params JournalLine[] lines)
    {
        return new JournalEntry(
            Guid.NewGuid(),
            new DateOnly(2026, 1, 15),
            Guid.NewGuid(),
            "Manual",
            Guid.NewGuid(),
            "Test entry",
            lines);
    }
}
