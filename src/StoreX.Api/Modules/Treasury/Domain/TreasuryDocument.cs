using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Domain;

/// <summary>
/// Shared data and life cycle of a receipt, a payment and a cash transfer.
/// Draft -> Confirmed -> Reversed. Only a draft can be edited.
/// The base class is not mapped by EF; each concrete type has its own table.
/// </summary>
public abstract class TreasuryDocument : AuditableEntity
{
    public const int NumberMaxLength = 30;
    public const int DescriptionMaxLength = 500;
    public const int ReversalReasonMaxLength = 500;

    public string Number { get; private set; } = string.Empty;
    public DateOnly Date { get; private set; }
    public decimal Amount { get; private set; }
    public string? Description { get; private set; }

    public DocumentStatus Status { get; private set; } = DocumentStatus.Draft;

    public Guid? JournalEntryId { get; private set; }
    public DateTime? ConfirmedAtUtc { get; private set; }

    public Guid? ReversalJournalEntryId { get; private set; }
    public DateTime? ReversedAtUtc { get; private set; }
    public string? ReversalReason { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    protected TreasuryDocument() { }

    protected TreasuryDocument(
        string number,
        DateOnly date,
        decimal amount,
        string? description)
    {
        if (string.IsNullOrWhiteSpace(number))
            throw new ArgumentException("Number cannot be empty.", nameof(number));

        var normalizedNumber = number.Trim().ToUpperInvariant();

        if (normalizedNumber.Length > NumberMaxLength)
            throw new ArgumentException(
                $"Number cannot exceed {NumberMaxLength} characters.", nameof(number));

        var common = NormalizeCommon(date, amount, description);

        Number = normalizedNumber;
        ApplyCommon(common);
    }

    /// <summary>Moves a draft to Confirmed and links its journal entry.</summary>
    public void Confirm(Guid journalEntryId, DateTime confirmedAtUtc)
    {
        if (Status != DocumentStatus.Draft)
            throw new InvalidOperationException(
                "Only a draft can be confirmed.");

        RequireId(journalEntryId, nameof(journalEntryId));

        Status = DocumentStatus.Confirmed;
        JournalEntryId = journalEntryId;
        ConfirmedAtUtc = confirmedAtUtc;
    }

    /// <summary>Moves a confirmed document to Reversed and links the reversing entry.</summary>
    public void Reverse(
        Guid reversalJournalEntryId,
        string reason,
        DateTime reversedAtUtc)
    {
        if (Status != DocumentStatus.Confirmed)
            throw new InvalidOperationException(
                "Only a confirmed document can be reversed.");

        RequireId(reversalJournalEntryId, nameof(reversalJournalEntryId));

        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException(
                "A reversal reason is required.", nameof(reason));

        var normalizedReason = reason.Trim();

        if (normalizedReason.Length > ReversalReasonMaxLength)
            throw new ArgumentException(
                $"Reversal reason cannot exceed {ReversalReasonMaxLength} characters.",
                nameof(reason));

        Status = DocumentStatus.Reversed;
        ReversalJournalEntryId = reversalJournalEntryId;
        ReversedAtUtc = reversedAtUtc;
        ReversalReason = normalizedReason;
    }

    protected void EnsureDraft()
    {
        if (Status != DocumentStatus.Draft)
            throw new InvalidOperationException(
                "Only a draft can be edited.");
    }

    protected static CommonValues NormalizeCommon(
        DateOnly date,
        decimal amount,
        string? description)
    {
        if (date == DateOnly.MinValue)
            throw new ArgumentException("Date is required.", nameof(date));

        if (amount <= 0)
            throw new ArgumentException(
                "Amount must be greater than zero.", nameof(amount));

        if (decimal.Round(amount, 2) != amount)
            throw new ArgumentException(
                "Amount cannot have more than 2 decimal places.", nameof(amount));

        var normalizedDescription = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();

        if (normalizedDescription?.Length > DescriptionMaxLength)
            throw new ArgumentException(
                $"Description cannot exceed {DescriptionMaxLength} characters.",
                nameof(description));

        return new CommonValues(date, amount, normalizedDescription);
    }

    protected void ApplyCommon(CommonValues values)
    {
        Date = values.Date;
        Amount = values.Amount;
        Description = values.Description;
    }

    protected static void RequireId(Guid id, string parameterName)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("A valid id is required.", parameterName);
    }

    protected static void ValidateTreasuryAccount(
        TreasuryAccountType type,
        Guid treasuryAccountId)
    {
        if (!Enum.IsDefined(type))
            throw new ArgumentException(
                "Treasury account type is not valid.", nameof(type));

        RequireId(treasuryAccountId, nameof(treasuryAccountId));
    }

    protected sealed record CommonValues(
        DateOnly Date,
        decimal Amount,
        string? Description);
}
