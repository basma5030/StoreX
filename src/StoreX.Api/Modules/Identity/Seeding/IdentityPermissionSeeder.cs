using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Seeding;
using StoreX.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Identity;

namespace StoreX.Api.Modules.Identity.Seeding;

public sealed class IdentityPermissionSeeder : IStoreXSeeder
{
    private readonly StoreXDbContext _dbContext;
    private readonly RoleManager<ApplicationRole> _roleManager;

    public IdentityPermissionSeeder(
     StoreXDbContext dbContext,
     RoleManager<ApplicationRole> roleManager)
    {
        _dbContext = dbContext;
        _roleManager = roleManager;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        foreach (var permissionCode in IdentityPermissions.All)
        {
            var exists = await _dbContext.Set<Permission>()
                .AnyAsync(
                    permission => permission.Code == permissionCode,
                    cancellationToken);

            if (exists)
                continue;

            _dbContext.Set<Permission>().Add(new Permission
            {
                Code = permissionCode,
                Description = permissionCode
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        // Get or create Admin role
        var adminRole = await _roleManager.FindByNameAsync(IdentityRoles.Admin);

        if (adminRole is null)
        {
            adminRole = new ApplicationRole(IdentityRoles.Admin);

            var result = await _roleManager.CreateAsync(adminRole);

            if (!result.Succeeded)
                throw new InvalidOperationException(
                    "Failed to create Admin role.");
        }

        // Assign all permissions to Admin
        var permissions = await _dbContext.Set<Permission>()
            .ToListAsync(cancellationToken);

        foreach (var permission in permissions)
        {
            var exists = await _dbContext.Set<RolePermission>()
                .AnyAsync(
                    rp => rp.RoleId == adminRole.Id &&
                          rp.PermissionId == permission.Id,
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
    }
}
