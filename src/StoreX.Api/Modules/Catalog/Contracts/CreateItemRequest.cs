namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record CreateItemRequest(
    string? Code,
    string? Name,
    Guid CategoryId,
    Guid UnitId);
