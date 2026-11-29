namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record UnitResponse(
    Guid Id,
    string Code,
    string Name,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
