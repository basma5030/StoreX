using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Domain;

public static class UnitErrors
{
    public const string NotFoundCode = "Catalog.Unit.NotFound";
    public const string DuplicateCodeCode = "Catalog.Unit.DuplicateCode";
    public const string ValidationCode = "Catalog.Unit.Validation";
    public const string InUseCode = "Catalog.Unit.InUse";

    public static readonly Error NotFound =
        new(NotFoundCode, "Unit was not found.");

    public static readonly Error DuplicateCode =
        new(DuplicateCodeCode, "A unit with this code already exists.");

    public static readonly Error InUse =
        new(InUseCode, "The unit cannot be archived because catalog items reference it.");
}
