namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record ItemResponse(
    Guid Id,
    string Code,
    string Name,
    Guid CategoryId,
    Guid UnitId,
    bool IsActive,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
