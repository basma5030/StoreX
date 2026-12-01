using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Domain;

public sealed class JournalLine : Entity
{
    public const int DescriptionMaxLength = 500;

    public Guid JournalEntryId { get; private set; }
    public int LineNumber { get; private set; }
    public Guid AccountId { get; private set; }
    public decimal Debit { get; private set; }
    public decimal Credit { get; private set; }
    public PartyType? PartyType { get; private set; }
    public Guid? PartyId { get; private set; }
    public string? Description { get; private set; }

    private JournalLine() { }

    public JournalLine(
        Guid accountId,
        decimal debit,
        decimal credit,
        PartyType? partyType = null,
        Guid? partyId = null,
        string? description = null)
    {
        if (accountId == Guid.Empty)
            throw new ArgumentException(
                "A journal line must have an account.", nameof(accountId));

        if (debit < 0 || credit < 0)
            throw new ArgumentException(
                "Debit and credit cannot be negative.");

        if (decimal.Round(debit, 2) != debit ||
            decimal.Round(credit, 2) != credit)
        {
            throw new ArgumentException(
                "Debit and credit cannot have more than 2 decimal places.");
        }

        if (debit > 0 && credit > 0)
            throw new ArgumentException(
                "A journal line cannot have both a debit and a credit.");

        if (debit == 0 && credit == 0)
            throw new ArgumentException(
                "A journal line must have a debit or a credit amount.");

        if (partyType.HasValue != partyId.HasValue)
            throw new ArgumentException(
                "PartyType and PartyId must be provided together.");

        if (partyType.HasValue && !Enum.IsDefined(partyType.Value))
            throw new ArgumentException(
                "PartyType is not valid.", nameof(partyType));

        if (partyId == Guid.Empty)
            throw new ArgumentException(
                "PartyId cannot be empty.", nameof(partyId));

        var normalizedDescription = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();

        if (normalizedDescription?.Length > DescriptionMaxLength)
            throw new ArgumentException(
                $"Line description cannot exceed {DescriptionMaxLength} characters.",
                nameof(description));

        AccountId = accountId;
        Debit = debit;
        Credit = credit;
        PartyType = partyType;
        PartyId = partyId;
        Description = normalizedDescription;
    }

    internal void AssignToEntry(Guid journalEntryId, int lineNumber)
    {
        JournalEntryId = journalEntryId;
        LineNumber = lineNumber;
    }
}
