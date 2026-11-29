using Microsoft.AspNetCore.Identity;
using System.Data;
using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Shared.Authorization;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Infrastructure.Seeding;

public sealed class IdentityPermissionSeeder : IStoreXSeeder
{
    private readonly StoreXDbContext _dbContext;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly IPermissionRegistry _permissionRegistry;
    private readonly IIdentityTransaction _identityTransaction;

    public IdentityPermissionSeeder(
        StoreXDbContext dbContext,
        RoleManager<ApplicationRole> roleManager,
        IPermissionRegistry permissionRegistry,
        IIdentityTransaction identityTransaction)
    {
        _dbContext = dbContext;
        _roleManager = roleManager;
        _permissionRegistry = permissionRegistry;
        _identityTransaction = identityTransaction;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        // Make permission and role provisioning safe when multiple app instances
        // start against the same database at the same time.
        await using var transaction = await _identityTransaction.BeginAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        await _identityTransaction.AcquireApplicationLockAsync(
            "StoreX:IdentityPermissions",
            cancellationToken);

        var registeredCodes = _permissionRegistry.GetAllPermissions()
            .Select(permission => permission.Code)
            .ToArray();

        // Keep obsolete permission rows for historical references, but remove
        // every role assignment so reintroducing the same code later does not
        // silently restore an old grant.
        var stalePermissionIds = await _dbContext.Set<Permission>()
            .Where(permission => !registeredCodes.Contains(permission.Code))
            .Select(permission => permission.Id)
            .ToListAsync(cancellationToken);

        if (stalePermissionIds.Count > 0)
        {
            var staleAssignments = await _dbContext.Set<RolePermission>()
                .Where(rolePermission =>
                    stalePermissionIds.Contains(rolePermission.PermissionId))
                .ToListAsync(cancellationToken);

            _dbContext.Set<RolePermission>().RemoveRange(staleAssignments);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        foreach (var permissionDefinition in _permissionRegistry.GetAllPermissions())
        {
            var permission = await _dbContext.Set<Permission>()
                .FirstOrDefaultAsync(
                    item => item.Code == permissionDefinition.Code,
                    cancellationToken);

            if (permission is null)
            {
                _dbContext.Set<Permission>().Add(new Permission
                {
                    Code = permissionDefinition.Code,
                    Description = permissionDefinition.Description
                });
                continue;
            }

            if (permission.Description != permissionDefinition.Description)
                permission.Description = permissionDefinition.Description;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var adminRole = await EnsureRoleAsync(IdentityRoles.Admin);
        await EnsureRoleAsync(IdentityRoles.Employee);

        // Provision only currently registered permissions for Admin. Historical
        // permission rows are retained, but are not re-granted after removal.
        var permissions = await _dbContext.Set<Permission>()
            .Where(permission => registeredCodes.Contains(permission.Code))
            .ToListAsync(cancellationToken);

        foreach (var permission in permissions)
        {
            var exists = await _dbContext.Set<RolePermission>()
                .AnyAsync(
                    rolePermission => rolePermission.RoleId == adminRole.Id &&
                                      rolePermission.PermissionId == permission.Id,
                    cancellationToken);

            if (exists)
                continue;

            _dbContext.Set<RolePermission>().Add(new RolePermission
            {
                RoleId = adminRole.Id,
                PermissionId = permission.Id
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<ApplicationRole> EnsureRoleAsync(string roleName)
    {
        var role = await _roleManager.FindByNameAsync(roleName);
        if (role is not null)
            return role;

        role = new ApplicationRole(roleName);
        var result = await _roleManager.CreateAsync(role);
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Failed to create the {roleName} role.");

        return role;
    }
}
