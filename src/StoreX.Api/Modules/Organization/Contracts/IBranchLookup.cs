namespace StoreX.Api.Modules.Organization.Contracts;

/// <summary>
/// Exposes the minimum branch information that other modules need without
/// exposing Organization's branch entity or persistence model.
/// </summary>
public interface IBranchLookup
{
    /// <summary>
    /// Finds a branch by its identifier.
    /// </summary>
    /// <remarks>
    /// Returns <see langword="null"/> when the branch does not exist or has been
    /// soft-deleted. An inactive branch is returned with <c>IsActive</c> set to
    /// <see langword="false"/> so the consuming module can apply its own policy.
    /// </remarks>
    Task<BranchLookupResponse?> FindByIdAsync(
        Guid branchId,
        CancellationToken cancellationToken = default);
}
