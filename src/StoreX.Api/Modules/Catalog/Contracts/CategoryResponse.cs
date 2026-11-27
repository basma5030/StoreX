namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record CategoryResponse(
    Guid Id,
    string Code,
    string Name,
    bool IsActive,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
