using StoreX.Api.Infrastructure.Authorization;
using StoreX.Api.Modules.Identity.Contracts;

namespace StoreX.Tests.Identity;

public sealed class PermissionRegistryTests
{
    [Fact]
    public void GetAllPermissions_ShouldAggregateContributionsFromRegisteredModules()
    {
        var registry = new PermissionRegistry(
        [
            new TestModulePermissions(
                "Identity",
                new ModulePermission("Users.Read", "Read users")),
            new TestModulePermissions(
                "Organization",
                new ModulePermission("Branches.Read", "Read branches"))
        ]);

        var permissions = registry.GetAllPermissions();

        Assert.Equal(2, permissions.Count);
        Assert.Contains(permissions, permission => permission.Code == "Users.Read");
        Assert.Contains(permissions, permission => permission.Code == "Branches.Read");
    }

    [Fact]
    public void Constructor_WhenModuleNameIsDuplicated_ShouldThrow()
    {
        var modules = new IModulePermissions[]
        {
            new TestModulePermissions("Identity"),
            new TestModulePermissions("identity")
        };

        Assert.Throws<InvalidOperationException>(
            () => new PermissionRegistry(modules));
    }

    [Fact]
    public void Constructor_WhenPermissionCodeIsDuplicated_ShouldThrow()
    {
        var modules = new IModulePermissions[]
        {
            new TestModulePermissions(
                "Catalog",
                new ModulePermission("Items.Read", "Read items")),
            new TestModulePermissions(
                "Other",
                new ModulePermission("items.read", "Read items differently"))
        };

        Assert.Throws<InvalidOperationException>(
            () => new PermissionRegistry(modules));
    }

    private sealed class TestModulePermissions : IModulePermissions
    {
        private readonly IReadOnlyCollection<ModulePermission> _permissions;

        public TestModulePermissions(
            string moduleName,
            params ModulePermission[] permissions)
        {
            ModuleName = moduleName;
            _permissions = permissions;
        }

        public string ModuleName { get; }

        public IReadOnlyCollection<ModulePermission> GetPermissions()
        {
            return _permissions;
        }
    }
}
