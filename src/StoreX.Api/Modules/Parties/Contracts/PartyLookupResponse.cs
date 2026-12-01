using StoreX.Api.Modules.Accounting.Contracts;

namespace StoreX.Api.Modules.Parties.Contracts;

/// <summary>
/// Limited party data for other modules.
/// IsActive is false for an inactive party. IsArchived is true for an
/// archived party. The caller decides whether to accept either state.
/// </summary>
public sealed record PartyLookupResponse(
    PartyType PartyType,
    Guid Id,
    string Code,
    string Name,
    bool IsActive,
    bool IsArchived);
