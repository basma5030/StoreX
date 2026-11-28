using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Persistence.Identity;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Tests.Identity;

public sealed class IdentityPermissionStoreTests
{
    [Fact]
    public async Task HasPermissionAsync_WhenUserIsActiveAdmin_ShouldGrantEveryPermission()
    {
        await using var context = CreateContext();
        var admin = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "active-admin",
            NormalizedUserName = "ACTIVE-ADMIN",
            DisplayName = "Active Admin",
            Email = "active-admin@storex.test",
            NormalizedEmail = "ACTIVE-ADMIN@STOREX.TEST",
            IsActive = true
        };
        var adminRole = new ApplicationRole(IdentityRoles.Admin)
        {
            Id = Guid.NewGuid(),
            NormalizedName = IdentityRoles.Admin.ToUpperInvariant(),
            IsActive = true
        };

        context.Users.Add(admin);
        context.Roles.Add(adminRole);
        context.UserRoles.Add(new IdentityUserRole<Guid>
        {
            UserId = admin.Id,
            RoleId = adminRole.Id
        });
        await context.SaveChangesAsync();

        var store = new EfIdentityPermissionStore(context);

        Assert.True(await store.HasPermissionAsync(
            admin.Id,
            "A.Future.Module.Permission"));
    }

    [Fact]
    public async Task HasPermissionAsync_WhenAdminIsInactive_ShouldNotGrantPermission()
    {
        await using var context = CreateContext();
        var admin = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "inactive-admin",
            NormalizedUserName = "INACTIVE-ADMIN",
            DisplayName = "Inactive Admin",
            Email = "inactive-admin@storex.test",
            NormalizedEmail = "INACTIVE-ADMIN@STOREX.TEST",
            IsActive = false
        };
        var adminRole = new ApplicationRole(IdentityRoles.Admin)
        {
            Id = Guid.NewGuid(),
            NormalizedName = IdentityRoles.Admin.ToUpperInvariant(),
            IsActive = true
        };

        context.Users.Add(admin);
        context.Roles.Add(adminRole);
        context.UserRoles.Add(new IdentityUserRole<Guid>
        {
            UserId = admin.Id,
            RoleId = adminRole.Id
        });
        await context.SaveChangesAsync();

        var store = new EfIdentityPermissionStore(context);

        Assert.False(await store.HasPermissionAsync(
            admin.Id,
            "A.Future.Module.Permission"));
    }

    [Fact]
    public async Task HasPermissionAsync_WhenAdminRoleIsInactive_ShouldNotGrantPermission()
    {
        await using var context = CreateContext();
        var admin = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "admin-with-inactive-role",
            NormalizedUserName = "ADMIN-WITH-INACTIVE-ROLE",
            DisplayName = "Admin",
            Email = "inactive-role@storex.test",
            NormalizedEmail = "INACTIVE-ROLE@STOREX.TEST",
            IsActive = true
        };
        var adminRole = new ApplicationRole(IdentityRoles.Admin)
        {
            Id = Guid.NewGuid(),
            NormalizedName = IdentityRoles.Admin.ToUpperInvariant(),
            IsActive = false
        };

        context.Users.Add(admin);
        context.Roles.Add(adminRole);
        context.UserRoles.Add(new IdentityUserRole<Guid>
        {
            UserId = admin.Id,
            RoleId = adminRole.Id
        });
        await context.SaveChangesAsync();

        var store = new EfIdentityPermissionStore(context);

        Assert.False(await store.HasPermissionAsync(
            admin.Id,
            "A.Future.Module.Permission"));
    }

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new StoreXDbContext(options);
    }
}
