namespace StoreX.Api.Modules.Catalog.Domain;

public static class CatalogPermissions
{
    public const string CategoriesRead = "Categories.Read";
    public const string CategoriesCreate = "Categories.Create";
    public const string CategoriesUpdate = "Categories.Update";
    public const string CategoriesArchive = "Categories.Archive";

    public const string UnitsRead = "Units.Read";
    public const string UnitsCreate = "Units.Create";
    public const string UnitsUpdate = "Units.Update";
    public const string UnitsArchive = "Units.Archive";

    public const string ItemsRead = "Items.Read";
    public const string ItemsCreate = "Items.Create";
    public const string ItemsUpdate = "Items.Update";
    public const string ItemsArchive = "Items.Archive";

    public const string PriceProposalsRead = "PriceProposals.Read";
    public const string PriceProposalsCreate = "PriceProposals.Create";
    public const string PriceProposalsApprove = "PriceProposals.Approve";
    public const string PriceProposalsReject = "PriceProposals.Reject";
    public const string PriceProposalsCancel = "PriceProposals.Cancel";
}
