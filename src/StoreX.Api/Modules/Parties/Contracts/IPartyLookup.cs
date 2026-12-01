using StoreX.Api.Modules.Accounting.Contracts;

namespace StoreX.Api.Modules.Parties.Contracts;

/// <summary>
/// Read-only party lookups for other modules.
/// A party that does not exist is returned as null in the single lookup,
/// and is simply missing from the result of the batch lookup.
/// An archived party is still returned, with IsArchived = true, because
/// journal lines may refer to it.
/// </summary>
public interface IPartyLookup
{
    Task<PartyLookupResponse?> FindAsync(
        PartyType partyType,
        Guid partyId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PartyLookupResponse>> FindManyAsync(
        IReadOnlyCollection<PartyKey> keys,
        CancellationToken cancellationToken = default);
}
