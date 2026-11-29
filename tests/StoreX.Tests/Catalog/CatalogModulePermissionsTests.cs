using StoreX.Api.Modules.Catalog.Seeding;

namespace StoreX.Tests.Catalog;

public sealed class CatalogModulePermissionsTests
{
    [Fact]
    public void GetPermissions_ShouldExposeAllCatalogPermissions()
    {
        var module = new CatalogModulePermissions();

        var permissions = module.GetPermissions();

        var expectedCodes = new[]
        {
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
        };

        Assert.Equal("Catalog", module.ModuleName);
        Assert.Equal(expectedCodes, permissions.Select(permission => permission.Code));
        Assert.All(
            permissions,
            permission => Assert.False(string.IsNullOrWhiteSpace(permission.Description)));
        Assert.Equal(
            permissions.Count,
            permissions.Select(permission => permission.Code)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count());
    }
}
