using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Organization.Application;

namespace StoreX.Api.Infrastructure.Persistence.Identity;

public sealed class EfBranchUserAssignmentChecker : IBranchUserAssignmentChecker
{
    private readonly StoreXDbContext _dbContext;

    public EfBranchUserAssignmentChecker(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<bool> HasAssignedUsersAsync(
        Guid branchId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Users
            .IgnoreQueryFilters()
            // Archived users count too: restoring one must not point at a missing branch.
            .AnyAsync(
                user => user.BranchId == branchId,
                cancellationToken);
    }
}
