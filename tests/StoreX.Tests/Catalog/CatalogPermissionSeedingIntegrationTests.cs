using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Seeding;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Tests.Catalog;

public sealed class CatalogPermissionSeedingIntegrationTests
{
    private static readonly string[] ExpectedCatalogPermissions =
    [
        "Categories.Read",
        "Categories.Create",
        "Categories.Update",
        "Categories.Archive",
        "Units.Read",
        "Units.Create",
        "Units.Update",
        "Units.Archive",
        "Items.Read",
        "Items.Create",
        "Items.Update",
        "Items.Archive",
        "PriceProposals.Read",
        "PriceProposals.Create",
        "PriceProposals.Approve",
        "PriceProposals.Reject",
        "PriceProposals.Cancel"
    ];

    [Fact]
    public async Task ApplicationStartup_ShouldSeedCatalogPermissionsAndGrantThemToAdmin()
    {
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();

        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var seededPermissions = await dbContext.Permissions
            .Where(permission => ExpectedCatalogPermissions.Contains(permission.Code))
            .OrderBy(permission => permission.Code)
            .ToListAsync();

        Assert.Equal(
            ExpectedCatalogPermissions.OrderBy(code => code),
            seededPermissions.Select(permission => permission.Code));

        Assert.All(
            seededPermissions,
            permission => Assert.False(string.IsNullOrWhiteSpace(permission.Description)));

        var adminRole = await roleManager.FindByNameAsync(IdentityRoles.Admin);
        Assert.NotNull(adminRole);

        var adminPermissionCodes = await dbContext.RolePermissions
            .Where(rolePermission => rolePermission.RoleId == adminRole.Id)
            .Select(rolePermission => rolePermission.Permission.Code)
            .Where(code => ExpectedCatalogPermissions.Contains(code))
            .OrderBy(code => code)
            .ToListAsync();

        Assert.Equal(
            ExpectedCatalogPermissions.OrderBy(code => code),
            adminPermissionCodes);

        var allRegisteredPermissionCodes = await dbContext.Permissions
            .OrderBy(permission => permission.Code)
            .Select(permission => permission.Code)
            .ToListAsync();

        var allAdminPermissionCodes = await dbContext.RolePermissions
            .Where(rolePermission => rolePermission.RoleId == adminRole.Id)
            .Select(rolePermission => rolePermission.Permission.Code)
            .OrderBy(code => code)
            .ToListAsync();

        Assert.Equal(allRegisteredPermissionCodes, allAdminPermissionCodes);
    }

    [Fact]
    public async Task IdentityPermissionSeeder_WhenRunAgain_ShouldRemainIdempotentForCatalog()
    {
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();

        var services = scope.ServiceProvider;
        var dbContext = services.GetRequiredService<StoreXDbContext>();
        var seeder = services.GetRequiredService<IEnumerable<IStoreXSeeder>>()
            .OfType<IdentityPermissionSeeder>()
            .Single();

        var permissionCountBefore = await dbContext.Permissions
            .CountAsync(permission => ExpectedCatalogPermissions.Contains(permission.Code));
        var assignmentCountBefore = await dbContext.RolePermissions
            .CountAsync(rolePermission =>
                ExpectedCatalogPermissions.Contains(rolePermission.Permission.Code));

        await seeder.SeedAsync();

        var permissionCountAfter = await dbContext.Permissions
            .CountAsync(permission => ExpectedCatalogPermissions.Contains(permission.Code));
        var assignmentCountAfter = await dbContext.RolePermissions
            .CountAsync(rolePermission =>
                ExpectedCatalogPermissions.Contains(rolePermission.Permission.Code));

        Assert.Equal(ExpectedCatalogPermissions.Length, permissionCountBefore);
        Assert.Equal(permissionCountBefore, permissionCountAfter);
        Assert.Equal(assignmentCountBefore, assignmentCountAfter);
    }
}
