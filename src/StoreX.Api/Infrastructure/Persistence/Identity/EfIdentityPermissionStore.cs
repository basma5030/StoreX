using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Infrastructure.Persistence.Identity;

public sealed class EfIdentityPermissionStore : IIdentityPermissionStore
{
    private readonly StoreXDbContext _dbContext;

    public EfIdentityPermissionStore(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<Permission>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.Permissions
            .AsNoTracking()
            .OrderBy(permission => permission.Code)
            .ToListAsync(cancellationToken);
    }

    public Task<Permission?> GetByIdAsync(
        Guid permissionId,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.Permissions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                permission => permission.Id == permissionId,
                cancellationToken);
    }

    public async Task<bool> HasPermissionAsync(
        Guid userId,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        var isActiveUser = await _dbContext.Users
            .AnyAsync(
                user => user.Id == userId && user.IsActive,
                cancellationToken);

        if (!isActiveUser)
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
        return await _dbContext.RolePermissions
            .Where(rolePermission => rolePermission.RoleId == roleId)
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
