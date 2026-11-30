using StoreX.Api.Modules.Catalog.Domain;
using StoreX.Api.Shared.Authorization;

namespace StoreX.Api.Modules.Catalog.Seeding;

public sealed class CatalogModulePermissions : IModulePermissions
{
    public string ModuleName => "Catalog";

    public IReadOnlyCollection<ModulePermission> GetPermissions()
    {
        return
        [
            new(CatalogPermissions.CategoriesRead, "View categories"),
            new(CatalogPermissions.CategoriesCreate, "Create categories"),
            new(CatalogPermissions.CategoriesUpdate, "Update categories"),
            new(CatalogPermissions.CategoriesArchive, "Archive categories"),

            new(CatalogPermissions.UnitsRead, "View units"),
            new(CatalogPermissions.UnitsCreate, "Create units"),
            new(CatalogPermissions.UnitsUpdate, "Update units"),
            new(CatalogPermissions.UnitsArchive, "Archive units"),

            new(CatalogPermissions.ItemsRead, "View items"),
            new(CatalogPermissions.ItemsCreate, "Create items"),
            new(CatalogPermissions.ItemsUpdate, "Update items"),
            new(CatalogPermissions.ItemsArchive, "Archive items"),

            new(CatalogPermissions.PriceProposalsRead, "View price proposals"),
            new(CatalogPermissions.PriceProposalsCreate, "Create price proposals"),
            new(CatalogPermissions.PriceProposalsApprove, "Approve price proposals"),
            new(CatalogPermissions.PriceProposalsReject, "Reject price proposals"),
            new(CatalogPermissions.PriceProposalsCancel, "Cancel pending price proposals")
        ];
    }
}
