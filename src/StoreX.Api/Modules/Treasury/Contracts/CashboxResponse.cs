namespace StoreX.Api.Modules.Treasury.Contracts;

public sealed record CashboxResponse(
    Guid Id,
    string Code,
    string Name,
    Guid BranchId,
    Guid AccountId,
    bool IsActive,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
