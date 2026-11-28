namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record UnitResponse(
    Guid Id,
    string Code,
    string Name,
    bool IsActive,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
