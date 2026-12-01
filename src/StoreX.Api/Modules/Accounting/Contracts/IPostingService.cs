using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Contracts;

/// <summary>
/// Posts and reverses journal entries.
/// Neither method calls SaveChangesAsync. The entry is added to the caller's
/// scoped DbContext, and the caller saves once together with its own record,
/// so both are saved or neither is. When a method returns a failure result,
/// the caller must not save.
/// </summary>
public interface IPostingService
{
    /// <summary>
    /// Posts a balanced entry. Fails when the entry is unbalanced, an account
    /// is missing, inactive or not postable, the period is closed or missing,
    /// the branch is invalid or inactive, or the source was already posted.
    /// Returns the new journal entry Id.
    /// </summary>
    Task<Result<Guid>> PostAsync(
        PostJournalEntryRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new entry that reverses a posted entry, linked to the original
    /// with a mandatory reason. Fails when the entry does not exist, was
    /// already reversed, or the reason is empty.
    /// Returns the Id of the reversing entry.
    /// </summary>
    Task<Result<Guid>> ReverseAsync(
        Guid journalEntryId,
        string reason,
        CancellationToken cancellationToken = default);
}
