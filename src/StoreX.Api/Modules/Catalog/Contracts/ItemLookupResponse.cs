namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record ItemLookupResponse(
    Guid Id,
    string Code,
    string Name,
    bool IsActive);
