using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Domain;

public static class CategoryErrors
{
    public const string NotFoundCode = "Catalog.Category.NotFound";
    public const string DuplicateCodeCode = "Catalog.Category.DuplicateCode";
    public const string ValidationCode = "Catalog.Category.Validation";

    public static readonly Error NotFound =
        new(NotFoundCode, "Category was not found.");

    public static readonly Error DuplicateCode =
        new(DuplicateCodeCode, "A category with this code already exists.");
}
