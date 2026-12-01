namespace StoreX.Api.Modules.Parties.Contracts;

public sealed record CreatePartyRequest(
    string? Code,
    string? Name,
    string? Phone = null,
    string? Email = null,
    string? Address = null,
    string? TaxNumber = null,
    decimal CreditLimit = 0m,
    string? Notes = null);
