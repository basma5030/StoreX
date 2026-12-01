namespace StoreX.Api.Modules.Accounting.Contracts;

/// <summary>
/// One line of a journal entry to post.
/// Exactly one of Debit and Credit must be greater than zero.
/// PartyType and PartyId must be both null or both set.
/// </summary>
public sealed record PostJournalLineRequest(
    Guid AccountId,
    decimal Debit,
    decimal Credit,
    PartyType? PartyType = null,
    Guid? PartyId = null,
    string? Description = null);
