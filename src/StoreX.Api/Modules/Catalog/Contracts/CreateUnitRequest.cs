namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record CreateUnitRequest(
    string? Code,
    string? Name);
