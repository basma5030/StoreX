using StoreX.Api.Modules.Accounting.Contracts;

namespace StoreX.Api.Modules.Parties.Contracts;

/// <summary>
/// Identifies one party. PartyType and PartyId always travel together.
/// </summary>
public sealed record PartyKey(PartyType PartyType, Guid PartyId);
