using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Persistence.Identity;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Modules.Organization.Entities;
using StoreX.Api.Shared.Authorization;
using StoreX.Api.Infrastructure.Authorization;

namespace StoreX.Tests.Identity;

public sealed class IdentityPermissionStoreTests
{
    [Fact]
    public async Task HasPermissionAsync_WhenActiveAdmin_ShouldGrantRegisteredPermissionsOnly()
    {
        await using var context = CreateContext();
        var admin = CreateUser("active-admin");
        var role = CreateRole(IdentityRoles.Admin);
        context.Users.Add(admin);
        context.Roles.Add(role);
        context.Permissions.Add(CreatePermission("Future.Module.Permission"));
        context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = admin.Id, RoleId = role.Id });
        await context.SaveChangesAsync();

        var store = CreateStore(context, "Future.Module.Permission");

        Assert.True(await store.HasPermissionAsync(admin.Id, "Future.Module.Permission"));
        Assert.False(await store.HasPermissionAsync(admin.Id, "Unknown.Permission"));
    }

    [Fact]
    public async Task HasPermissionAsync_WhenAdminIsInactive_ShouldDeny()
    {
        await using var context = CreateContext();
        var admin = CreateUser("inactive-admin", isActive: false);
        var role = CreateRole(IdentityRoles.Admin);
        context.Users.Add(admin);
        context.Roles.Add(role);
        context.Permissions.Add(CreatePermission("Future.Module.Permission"));
        context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = admin.Id, RoleId = role.Id });
        await context.SaveChangesAsync();

        Assert.False(await CreateStore(context, "Future.Module.Permission")
            .HasPermissionAsync(admin.Id, "Future.Module.Permission"));
    }

    [Fact]
    public async Task HasPermissionAsync_WhenAdminRoleIsInactive_ShouldDeny()
    {
        await using var context = CreateContext();
        var admin = CreateUser("admin-inactive-role");
        var role = CreateRole(IdentityRoles.Admin, isActive: false);
        context.Users.Add(admin);
        context.Roles.Add(role);
        context.Permissions.Add(CreatePermission("Future.Module.Permission"));
        context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = admin.Id, RoleId = role.Id });
        await context.SaveChangesAsync();

        Assert.False(await CreateStore(context, "Future.Module.Permission")
            .HasPermissionAsync(admin.Id, "Future.Module.Permission"));
    }

    [Fact]
    public async Task HasPermissionAsync_WhenAssignedBranchIsInactive_ShouldDeny()
    {
        await using var context = CreateContext();
        var branch = CreateBranch("PERM-INACTIVE");
        branch.SetActive(false);
        var employee = CreateUser("employee");
        employee.BranchId = branch.Id;
        var role = CreateRole(IdentityRoles.Employee);
        var permission = CreatePermission("Branches.Read");

        context.Branches.Add(branch);
        context.Users.Add(employee);
        context.Roles.Add(role);
        context.Permissions.Add(permission);
        context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = employee.Id, RoleId = role.Id });
        context.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
        await context.SaveChangesAsync();

        Assert.False(await CreateStore(context, permission.Code)
            .HasPermissionAsync(employee.Id, permission.Code));
    }

    [Fact]
    public async Task HasPermissionAsync_WhenAssignedBranchIsSoftDeleted_ShouldDeny()
    {
        await using var context = CreateContext();
        var branch = CreateBranch("PERM-DELETED");
        branch.IsDeleted = true;
        var employee = CreateUser("employee-deleted-branch");
        employee.BranchId = branch.Id;
        var role = CreateRole(IdentityRoles.Employee);
        var permission = CreatePermission("Branches.Read");

        context.Branches.Add(branch);
        context.Users.Add(employee);
        context.Roles.Add(role);
        context.Permissions.Add(permission);
        context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = employee.Id, RoleId = role.Id });
        context.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
        await context.SaveChangesAsync();

        Assert.False(await new EfIdentityPermissionStore(context)
            .HasPermissionAsync(employee.Id, permission.Code));
    }

    [Fact]
    public async Task HasPermissionAsync_WhenBranchAndPermissionAreActive_ShouldGrant()
    {
        await using var context = CreateContext();
        var branch = CreateBranch("PERM-ACTIVE");
        var employee = CreateUser("employee-active-branch");
        employee.BranchId = branch.Id;
        var role = CreateRole(IdentityRoles.Employee);
        var permission = CreatePermission("Branches.Read");

        context.Branches.Add(branch);
        context.Users.Add(employee);
        context.Roles.Add(role);
        context.Permissions.Add(permission);
        context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = employee.Id, RoleId = role.Id });
        context.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id });
        await context.SaveChangesAsync();

        Assert.True(await new EfIdentityPermissionStore(context)
            .HasPermissionAsync(employee.Id, permission.Code));
    }


    [Fact]
    public async Task HasPermissionAsync_WhenPermissionIsStale_ShouldDenyAdminAndEmployee()
    {
        await using var context = CreateContext();
        var admin = CreateUser("admin-with-stale-permission");
        var employee = CreateUser("employee-with-stale-permission");
        var adminRole = CreateRole(IdentityRoles.Admin);
        var employeeRole = CreateRole(IdentityRoles.Employee);
        var stalePermission = CreatePermission("Removed.Module.Permission");

        context.Users.AddRange(admin, employee);
        context.Roles.AddRange(adminRole, employeeRole);
        context.Permissions.Add(stalePermission);
        context.UserRoles.AddRange(
            new IdentityUserRole<Guid> { UserId = admin.Id, RoleId = adminRole.Id },
            new IdentityUserRole<Guid> { UserId = employee.Id, RoleId = employeeRole.Id });
        context.RolePermissions.Add(new RolePermission
        {
            RoleId = employeeRole.Id,
            PermissionId = stalePermission.Id
        });
        await context.SaveChangesAsync();

        var store = CreateStore(context, "Current.Module.Permission");

        Assert.False(await store.HasPermissionAsync(admin.Id, stalePermission.Code));
        Assert.False(await store.HasPermissionAsync(employee.Id, stalePermission.Code));
    }

    [Fact]
    public async Task PermissionQueries_ShouldHideStaleDatabaseRows()
    {
        await using var context = CreateContext();
        var role = CreateRole(IdentityRoles.Employee);
        var current = CreatePermission("Current.Module.Permission");
        var stale = CreatePermission("Removed.Module.Permission");
        context.Roles.Add(role);
        context.Permissions.AddRange(current, stale);
        context.RolePermissions.AddRange(
            new RolePermission { RoleId = role.Id, PermissionId = current.Id },
            new RolePermission { RoleId = role.Id, PermissionId = stale.Id });
        await context.SaveChangesAsync();

        var store = CreateStore(context, current.Code);

        Assert.Equal(new[] { current.Code }, (await store.GetAllAsync()).Select(x => x.Code));
        Assert.Null(await store.GetByIdAsync(stale.Id));
        Assert.Equal(new[] { current.Code },
            (await store.GetByRoleIdAsync(role.Id)).Select(x => x.Code));
    }

    private static EfIdentityPermissionStore CreateStore(
        StoreXDbContext context,
        params string[] registeredCodes)
    {
        var module = new TestModulePermissions(
            "Test",
            registeredCodes.Select(code => new ModulePermission(code, code)).ToArray());
        var registry = new PermissionRegistry([module]);
        return new EfIdentityPermissionStore(context, registry);
    }

    private sealed class TestModulePermissions : IModulePermissions
    {
        public TestModulePermissions(string moduleName, params ModulePermission[] permissions)
        {
            ModuleName = moduleName;
            Permissions = permissions;
        }

        public string ModuleName { get; }
        private IReadOnlyCollection<ModulePermission> Permissions { get; }
        public IReadOnlyCollection<ModulePermission> GetPermissions() => Permissions;
    }

    private static ApplicationUser CreateUser(string name, bool isActive = true) => new()
    {
        Id = Guid.NewGuid(),
        UserName = name,
        NormalizedUserName = name.ToUpperInvariant(),
        DisplayName = name,
        Email = $"{name}@storex.test",
        NormalizedEmail = $"{name}@storex.test".ToUpperInvariant(),
        IsActive = isActive
    };

    private static ApplicationRole CreateRole(string name, bool isActive = true) => new(name)
    {
        Id = Guid.NewGuid(),
        NormalizedName = name.ToUpperInvariant(),
        IsActive = isActive
    };

    private static Permission CreatePermission(string code) => new()
    {
        Code = code,
        Description = code
    };

    private static Branch CreateBranch(string code) =>
        new(code, "Permission Test Branch", "Permission Test Address");

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new StoreXDbContext(options);
    }
}
