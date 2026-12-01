namespace StoreX.Api.Modules.Treasury.Contracts;

public sealed record UpdateBankAccountRequest(
    string? Name,
    string? BankName,
    string? AccountNumber);
