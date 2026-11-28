namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record UpdateItemRequest(
    string? Name,
    Guid CategoryId,
    Guid UnitId);
