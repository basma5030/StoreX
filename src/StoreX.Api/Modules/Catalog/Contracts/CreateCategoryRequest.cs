namespace StoreX.Api.Modules.Catalog.Contracts;

public sealed record CreateCategoryRequest(
    string? Code,
    string? Name);
