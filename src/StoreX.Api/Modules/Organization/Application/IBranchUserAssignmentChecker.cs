namespace StoreX.Api.Modules.Organization.Application;

public interface IBranchUserAssignmentChecker
{
    Task<bool> HasAssignedUsersAsync(
        Guid branchId,
        CancellationToken cancellationToken = default);
}
