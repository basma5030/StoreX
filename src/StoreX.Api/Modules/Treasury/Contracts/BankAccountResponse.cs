namespace StoreX.Api.Modules.Treasury.Contracts;

public sealed record BankAccountResponse(
    Guid Id,
    string Code,
    string Name,
    string BankName,
    string AccountNumber,
    Guid AccountId,
    bool IsActive,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
