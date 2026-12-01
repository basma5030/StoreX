using StoreX.Api.Modules.Accounting.Contracts;

namespace StoreX.Api.Modules.Parties.Contracts;

public sealed record PartyResponse(
    PartyType PartyType,
    Guid Id,
    string Code,
    string Name,
    string? Phone,
    string? Email,
    string? Address,
    string? TaxNumber,
    decimal CreditLimit,
    string? Notes,
    bool IsActive,
    bool IsArchived,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
