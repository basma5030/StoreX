using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Shared.Authorization;

namespace StoreX.Api.Infrastructure.Persistence.Identity;

public sealed class EfIdentityPermissionStore : IIdentityPermissionStore
{
    private readonly StoreXDbContext _dbContext;
    private readonly IPermissionRegistry _permissionRegistry;

    public EfIdentityPermissionStore(
        StoreXDbContext dbContext,
        IPermissionRegistry permissionRegistry)
    {
        _dbContext = dbContext;
        _permissionRegistry = permissionRegistry;
    }

    private string[] GetRegisteredPermissionCodes() =>
        _permissionRegistry.GetAllPermissions()
            .Select(permission => permission.Code)
            .ToArray();

    public async Task<IReadOnlyList<Permission>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var registeredCodes = GetRegisteredPermissionCodes();

        return await _dbContext.Permissions
            .AsNoTracking()
            .Where(permission => registeredCodes.Contains(permission.Code))
            .OrderBy(permission => permission.Code)
            .ToListAsync(cancellationToken);
    }

    public Task<Permission?> GetByIdAsync(
        Guid permissionId,
        CancellationToken cancellationToken = default)
    {
        var registeredCodes = GetRegisteredPermissionCodes();

        return _dbContext.Permissions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                permission => permission.Id == permissionId &&
                              registeredCodes.Contains(permission.Code),
                cancellationToken);
    }

    public async Task<bool> HasPermissionAsync(
        Guid userId,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        var user = await _dbContext.Users
            .Where(user => user.Id == userId && user.IsActive)
            .Select(user => new { user.BranchId })
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
            return false;

        // Revalidate branch state on every authorized request so an existing
        // access token cannot keep operating on a deactivated/archived branch.
        if (user.BranchId.HasValue)
        {
            var hasActiveBranch = await _dbContext.Branches
                .AnyAsync(
                    branch => branch.Id == user.BranchId.Value && branch.IsActive,
                    cancellationToken);

            if (!hasActiveBranch)
                return false;
        }

        // The module registry is the source of truth. A stale database row
        // must never authorize a permission removed from its module definition.
        var registeredCodes = GetRegisteredPermissionCodes();
        if (!registeredCodes.Contains(permissionCode, StringComparer.OrdinalIgnoreCase))
            return false;

        var isRegisteredPermission = await _dbContext.Permissions
            .AnyAsync(
                permission => permission.Code == permissionCode,
                cancellationToken);

        if (!isRegisteredPermission)
            return false;

        // Admin is a system-wide role: its permissions are implicit and cannot
        // be lost when a role-permission row is changed or a new module is added.
        var hasActiveAdminRole = await _dbContext.UserRoles
            .Where(userRole => userRole.UserId == userId)
            .Join(
                _dbContext.Roles,
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => role)
            .AnyAsync(
                role => role.IsActive &&
                        role.NormalizedName == IdentityRoles.Admin.ToUpperInvariant(),
                cancellationToken);

        if (hasActiveAdminRole)
            return true;

        return await _dbContext.UserRoles
            .Where(userRole => userRole.UserId == userId)
            .Join(
                _dbContext.Roles,
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => new { userRole, role })
            .Where(x => x.role.IsActive)
            .Join(
                _dbContext.RolePermissions,
                x => x.role.Id,
                rolePermission => rolePermission.RoleId,
                (x, rolePermission) => rolePermission)
            .AnyAsync(
                rolePermission =>
                    rolePermission.Permission.Code == permissionCode,
                cancellationToken);
    }

    public Task<bool> IsAssignedAsync(
        Guid roleId,
        Guid permissionId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.RolePermissions
            .AnyAsync(
                rolePermission =>
                    rolePermission.RoleId == roleId &&
                    rolePermission.PermissionId == permissionId,
                cancellationToken);
    }

    public void AddToRole(Guid roleId, Guid permissionId)
    {
        _dbContext.RolePermissions.Add(new RolePermission
        {
            RoleId = roleId,
            PermissionId = permissionId
        });
    }

    public void RemoveFromRole(RolePermission rolePermission)
    {
        _dbContext.RolePermissions.Remove(rolePermission);
    }

    public Task<RolePermission?> GetRolePermissionAsync(
        Guid roleId,
        Guid permissionId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.RolePermissions
            .FirstOrDefaultAsync(
                rolePermission =>
                    rolePermission.RoleId == roleId &&
                    rolePermission.PermissionId == permissionId,
                cancellationToken);
    }

    public async Task<IReadOnlyList<Permission>> GetByRoleIdAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        var registeredCodes = GetRegisteredPermissionCodes();

        return await _dbContext.RolePermissions
            .Where(rolePermission => rolePermission.RoleId == roleId &&
                                     registeredCodes.Contains(rolePermission.Permission.Code))
            .Select(rolePermission => rolePermission.Permission)
            .AsNoTracking()
            .OrderBy(permission => permission.Code)
            .ToListAsync(cancellationToken);
    }

    public Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        return _dbContext.SaveChangesAsync(cancellationToken);
    }
}
