namespace StoreX.Api.Modules.Accounting.Contracts;

public sealed record AccountLookupResponse(
    Guid Id,
    string Code,
    string Name,
    string? SystemKey,
    bool IsActive,
    bool IsPostable);
