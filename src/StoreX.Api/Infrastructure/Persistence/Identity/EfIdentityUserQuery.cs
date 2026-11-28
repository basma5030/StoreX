using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Identity.Application;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Infrastructure.Persistence.Identity;

public sealed class EfIdentityUserQuery : IIdentityUserQuery
{
    private readonly StoreXDbContext _dbContext;

    public EfIdentityUserQuery(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<UserResponse>> GetAllActiveAsync(
        Guid? branchId,
        bool includeAllBranches,
        CancellationToken cancellationToken = default)
    {
        var users = _dbContext.Users
            .AsNoTracking()
            .Where(user => !user.IsDeleted);

        if (!includeAllBranches)
        {
            if (!branchId.HasValue)
                return Array.Empty<UserResponse>();

            users = users.Where(user => user.BranchId == branchId.Value);
        }

        return await users
            .OrderBy(user => user.DisplayName)
            .Select(user => new UserResponse(
                user.Id,
                user.UserName!,
                user.DisplayName,
                user.Email!,
                user.BranchId,
                user.IsActive,
                user.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public Task<ApplicationUser?> FindIncludingDeletedAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                user => user.Id == userId,
                cancellationToken);
    }

    public Task<int> CountActiveAdminsAsync(
        CancellationToken cancellationToken = default)
    {
        // Use a scalar database query, not tracked Identity entities. A user
        // loaded before acquiring the admin lock can otherwise remain stale in
        // the DbContext identity map after another request commits a deactivation.
        var adminRoleName = IdentityRoles.Admin.ToUpperInvariant();

        return _dbContext.Users
            .Where(user => user.IsActive)
            .CountAsync(
                user => _dbContext.UserRoles.Any(userRole =>
                    userRole.UserId == user.Id &&
                    _dbContext.Roles.Any(role =>
                        role.Id == userRole.RoleId &&
                        role.IsActive &&
                        role.NormalizedName == adminRoleName)),
                cancellationToken);
    }
}
