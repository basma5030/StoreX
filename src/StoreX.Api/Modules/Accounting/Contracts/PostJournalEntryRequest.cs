namespace StoreX.Api.Modules.Accounting.Contracts;

/// <summary>
/// A request to post a journal entry.
/// SourceType and SourceId identify the business record that caused the
/// entry (for example "Treasury.Receipt" and the receipt Id). The pair is
/// unique, so the same source cannot be posted twice.
/// </summary>
public sealed record PostJournalEntryRequest(
    Guid BranchId,
    DateOnly EntryDate,
    string SourceType,
    Guid SourceId,
    string Description,
    IReadOnlyList<PostJournalLineRequest> Lines);
