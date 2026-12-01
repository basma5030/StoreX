namespace StoreX.Api.Modules.Accounting.Contracts;

public sealed record AccountResponse(
    Guid Id,
    string Code,
    string Name,
    string Type,
    Guid? ParentId,
    bool IsPostable,
    bool IsActive,
    string? SystemKey,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    string RowVersion);
