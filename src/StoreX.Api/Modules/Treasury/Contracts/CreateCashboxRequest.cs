namespace StoreX.Api.Modules.Treasury.Contracts;

public sealed record CreateCashboxRequest(
    string? Code,
    string? Name,
    Guid BranchId,
    Guid AccountId);
