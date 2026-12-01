using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Parties.Contracts;

namespace StoreX.Tests;

internal sealed class TreasuryFakePartyLookup : IPartyLookup
{
    private readonly Dictionary<(PartyType, Guid), PartyLookupResponse> _parties = [];

    public PartyLookupResponse Add(
        PartyType partyType,
        bool isActive = true,
        bool isArchived = false)
    {
        var id = Guid.NewGuid();

        var party = new PartyLookupResponse(
            partyType, id, "P-" + id.ToString("N")[..6], "Party", isActive, isArchived);

        _parties[(partyType, id)] = party;

        return party;
    }

    // Changes the state of an existing party, e.g. archived after a draft was saved.
    public void SetState(
        PartyType partyType,
        Guid partyId,
        bool isActive,
        bool isArchived)
    {
        var existing = _parties[(partyType, partyId)];

        _parties[(partyType, partyId)] = existing with
        {
            IsActive = isActive,
            IsArchived = isArchived
        };
    }

    public Task<PartyLookupResponse?> FindAsync(
        PartyType partyType,
        Guid partyId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_parties.GetValueOrDefault((partyType, partyId)));
    }

    public Task<IReadOnlyList<PartyLookupResponse>> FindManyAsync(
        IReadOnlyCollection<PartyKey> keys,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<PartyLookupResponse> found = keys
            .Select(key => _parties.GetValueOrDefault((key.PartyType, key.PartyId)))
            .OfType<PartyLookupResponse>()
            .ToList();

        return Task.FromResult(found);
    }
}
