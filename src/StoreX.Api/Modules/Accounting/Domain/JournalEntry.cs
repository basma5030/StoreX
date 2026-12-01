using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Domain;

public sealed class JournalEntry : AuditableEntity
{
    public const int SourceTypeMaxLength = 100;
    public const int DescriptionMaxLength = 500;
    public const int ReversalReasonMaxLength = 500;

    private readonly List<JournalLine> _lines = [];

    public Guid BranchId { get; private set; }
    public DateOnly EntryDate { get; private set; }
    public Guid AccountingPeriodId { get; private set; }
    public string SourceType { get; private set; } = string.Empty;
    public Guid SourceId { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public Guid? ReversalOfEntryId { get; private set; }
    public string? ReversalReason { get; private set; }

    public IReadOnlyCollection<JournalLine> Lines => _lines;

    public decimal TotalDebit => _lines.Sum(line => line.Debit);
    public decimal TotalCredit => _lines.Sum(line => line.Credit);

    private JournalEntry() { }

    public JournalEntry(
        Guid branchId,
        DateOnly entryDate,
        Guid accountingPeriodId,
        string sourceType,
        Guid sourceId,
        string description,
        IEnumerable<JournalLine> lines,
        Guid? reversalOfEntryId = null,
        string? reversalReason = null)
    {
        ArgumentNullException.ThrowIfNull(lines);

        if (branchId == Guid.Empty)
            throw new ArgumentException(
                "A journal entry must belong to a branch.", nameof(branchId));

        if (accountingPeriodId == Guid.Empty)
            throw new ArgumentException(
                "A journal entry must belong to an accounting period.",
                nameof(accountingPeriodId));

        if (string.IsNullOrWhiteSpace(sourceType))
            throw new ArgumentException(
                "Source type is required.", nameof(sourceType));

        var normalizedSourceType = sourceType.Trim();

        if (normalizedSourceType.Length > SourceTypeMaxLength)
            throw new ArgumentException(
                $"Source type cannot exceed {SourceTypeMaxLength} characters.",
                nameof(sourceType));

        if (sourceId == Guid.Empty)
            throw new ArgumentException(
                "Source id is required.", nameof(sourceId));

        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException(
                "Journal entry description is required.", nameof(description));

        var normalizedDescription = description.Trim();

        if (normalizedDescription.Length > DescriptionMaxLength)
            throw new ArgumentException(
                $"Description cannot exceed {DescriptionMaxLength} characters.",
                nameof(description));

        if (reversalOfEntryId == Guid.Empty)
            throw new ArgumentException(
                "ReversalOfEntryId cannot be empty.", nameof(reversalOfEntryId));

        var normalizedReason = string.IsNullOrWhiteSpace(reversalReason)
            ? null
            : reversalReason.Trim();

        if (normalizedReason?.Length > ReversalReasonMaxLength)
            throw new ArgumentException(
                $"Reversal reason cannot exceed {ReversalReasonMaxLength} characters.",
                nameof(reversalReason));

        var lineList = lines.ToList();

        if (lineList.Count < 2)
            throw new ArgumentException(
                "A journal entry must have at least two lines.", nameof(lines));

        if (lineList.Any(line => line is null))
            throw new ArgumentException(
                "A journal entry cannot contain null lines.", nameof(lines));

        var totalDebit = lineList.Sum(line => line.Debit);
        var totalCredit = lineList.Sum(line => line.Credit);

        if (totalDebit != totalCredit)
            throw new ArgumentException(
                "A journal entry must be balanced: total debit must equal total credit.",
                nameof(lines));

        BranchId = branchId;
        EntryDate = entryDate;
        AccountingPeriodId = accountingPeriodId;
        SourceType = normalizedSourceType;
        SourceId = sourceId;
        Description = normalizedDescription;
        ReversalOfEntryId = reversalOfEntryId;
        ReversalReason = normalizedReason;

        var lineNumber = 1;

        foreach (var line in lineList)
        {
            line.AssignToEntry(Id, lineNumber++);
            _lines.Add(line);
        }
    }
}
