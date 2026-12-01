namespace StoreX.Api.Modules.Parties.Contracts;

public sealed record UpdatePartyRequest(
    string? Name,
    string? Phone = null,
    string? Email = null,
    string? Address = null,
    string? TaxNumber = null,
    decimal CreditLimit = 0m,
    string? Notes = null);
