using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;

namespace StoreX.Tests;

public class JournalEntryTests
{
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid PeriodId = Guid.NewGuid();
    private static readonly Guid AccountA = Guid.NewGuid();
    private static readonly Guid AccountB = Guid.NewGuid();
    private static readonly Guid AccountC = Guid.NewGuid();

    [Fact]
    public void Constructor_WithBalancedLines_ShouldCreateEntry()
    {
        var sourceId = Guid.NewGuid();

        var entry = new JournalEntry(
            BranchId,
            new DateOnly(2026, 1, 15),
            PeriodId,
            "SalesInvoice",
            sourceId,
            "Sales invoice #1",
            BalancedLines(100m));

        Assert.Equal(BranchId, entry.BranchId);
        Assert.Equal(new DateOnly(2026, 1, 15), entry.EntryDate);
        Assert.Equal(PeriodId, entry.AccountingPeriodId);
        Assert.Equal("SalesInvoice", entry.SourceType);
        Assert.Equal(sourceId, entry.SourceId);
        Assert.Equal("Sales invoice #1", entry.Description);
        Assert.Equal(2, entry.Lines.Count);
        Assert.Equal(100m, entry.TotalDebit);
        Assert.Equal(100m, entry.TotalCredit);
        Assert.Null(entry.ReversalOfEntryId);
        Assert.Null(entry.ReversalReason);
    }

    [Fact]
    public void Constructor_ShouldNumberLinesAndLinkThemToEntry()
    {
        var entry = CreateEntry(BalancedLines(100m));

        var lines = entry.Lines.ToList();

        Assert.Equal(1, lines[0].LineNumber);
        Assert.Equal(2, lines[1].LineNumber);
        Assert.All(lines, line => Assert.Equal(entry.Id, line.JournalEntryId));
    }

    [Fact]
    public void Constructor_WithThreeBalancedLines_ShouldSucceed()
    {
        var customerId = Guid.NewGuid();

        var lines = new[]
        {
            new JournalLine(
                AccountA, 100m, 0m,
                partyType: PartyType.Customer,
                partyId: customerId),
            new JournalLine(AccountB, 0m, 60m),
            new JournalLine(AccountC, 0m, 40m)
        };

        var entry = CreateEntry(lines);

        Assert.Equal(3, entry.Lines.Count);
        Assert.Equal(100m, entry.TotalDebit);
        Assert.Equal(100m, entry.TotalCredit);
    }

    [Fact]
    public void Constructor_WithOneLine_ShouldThrow()
    {
        var lines = new[] { new JournalLine(AccountA, 100m, 0m) };

        Assert.Throws<ArgumentException>(() => CreateEntry(lines));
    }

    [Fact]
    public void Constructor_WithNoLines_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateEntry(Array.Empty<JournalLine>()));
    }

    [Fact]
    public void Constructor_WithUnbalancedLines_ShouldThrow()
    {
        var lines = new[]
        {
            new JournalLine(AccountA, 100m, 0m),
            new JournalLine(AccountB, 0m, 99.99m)
        };

        Assert.Throws<ArgumentException>(() => CreateEntry(lines));
    }

    [Fact]
    public void Constructor_WithNullLinesArgument_ShouldThrow()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new JournalEntry(
                BranchId,
                new DateOnly(2026, 1, 15),
                PeriodId,
                "Manual",
                Guid.NewGuid(),
                "Description",
                null!));
    }

    [Fact]
    public void Constructor_WithNullLineInside_ShouldThrow()
    {
        var lines = new JournalLine[]
        {
            new JournalLine(AccountA, 100m, 0m),
            null!
        };

        Assert.Throws<ArgumentException>(() => CreateEntry(lines));
    }

    [Fact]
    public void Constructor_WithEmptyBranchId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateEntry(BalancedLines(10m), branchId: Guid.Empty));
    }

    [Fact]
    public void Constructor_WithEmptyPeriodId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateEntry(BalancedLines(10m), periodId: Guid.Empty));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_WithBlankSourceType_ShouldThrow(string sourceType)
    {
        Assert.Throws<ArgumentException>(() =>
            CreateEntry(BalancedLines(10m), sourceType: sourceType));
    }

    [Fact]
    public void Constructor_WithTooLongSourceType_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateEntry(
                BalancedLines(10m),
                sourceType: new string('x', JournalEntry.SourceTypeMaxLength + 1)));
    }

    [Fact]
    public void Constructor_WithEmptySourceId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateEntry(BalancedLines(10m), sourceId: Guid.Empty));
    }

    [Fact]
    public void Constructor_WithBlankDescription_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateEntry(BalancedLines(10m), description: "  "));
    }

    [Fact]
    public void Constructor_WithTooLongDescription_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateEntry(
                BalancedLines(10m),
                description: new string('x', JournalEntry.DescriptionMaxLength + 1)));
    }

    [Fact]
    public void Constructor_ShouldTrimSourceTypeAndDescription()
    {
        var entry = CreateEntry(
            BalancedLines(10m),
            sourceType: "  SalesInvoice  ",
            description: "  Invoice  ");

        Assert.Equal("SalesInvoice", entry.SourceType);
        Assert.Equal("Invoice", entry.Description);
    }

    [Fact]
    public void Constructor_AsReversal_ShouldKeepOriginalIdAndTrimReason()
    {
        var originalId = Guid.NewGuid();

        var entry = CreateEntry(
            BalancedLines(10m),
            reversalOfEntryId: originalId,
            reversalReason: "  Wrong customer  ");

        Assert.Equal(originalId, entry.ReversalOfEntryId);
        Assert.Equal("Wrong customer", entry.ReversalReason);
    }

    [Fact]
    public void Constructor_WithEmptyReversalOfEntryId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateEntry(
                BalancedLines(10m),
                reversalOfEntryId: Guid.Empty));
    }

    [Fact]
    public void Constructor_WithTooLongReversalReason_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateEntry(
                BalancedLines(10m),
                reversalOfEntryId: Guid.NewGuid(),
                reversalReason: new string('x', JournalEntry.ReversalReasonMaxLength + 1)));
    }

    // ---------- Helpers ----------

    private static JournalLine[] BalancedLines(decimal amount)
    {
        return
        [
            new JournalLine(AccountA, amount, 0m),
            new JournalLine(AccountB, 0m, amount)
        ];
    }

    private static JournalEntry CreateEntry(
        IEnumerable<JournalLine> lines,
        Guid? branchId = null,
        Guid? periodId = null,
        string sourceType = "Manual",
        Guid? sourceId = null,
        string description = "Test entry",
        Guid? reversalOfEntryId = null,
        string? reversalReason = null)
    {
        return new JournalEntry(
            branchId ?? BranchId,
            new DateOnly(2026, 1, 15),
            periodId ?? PeriodId,
            sourceType,
            sourceId ?? Guid.NewGuid(),
            description,
            lines,
            reversalOfEntryId,
            reversalReason);
    }
}
