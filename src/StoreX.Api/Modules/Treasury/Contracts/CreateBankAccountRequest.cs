namespace StoreX.Api.Modules.Treasury.Contracts;

public sealed record CreateBankAccountRequest(
    string? Code,
    string? Name,
    string? BankName,
    string? AccountNumber,
    Guid AccountId);
