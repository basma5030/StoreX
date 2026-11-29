using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Domain;

public static class ItemErrors
{
    public const string NotFoundCode = "Catalog.Item.NotFound";
    public const string DuplicateCodeCode = "Catalog.Item.DuplicateCode";
    public const string ValidationCode = "Catalog.Item.Validation";
    public const string HasHistoryCode = "Catalog.Item.HasHistory";

    public static readonly Error NotFound =
        new(NotFoundCode, "Item was not found.");

    public static readonly Error DuplicateCode =
        new(DuplicateCodeCode, "An item with this code already exists.");

    public static readonly Error HasHistory =
        new(HasHistoryCode, "The item cannot be archived because price or proposal history references it.");
}
