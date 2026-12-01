using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Parties.Contracts;

namespace StoreX.Tests.Fakes;

public sealed class FakePartyLookup : IPartyLookup
{
    private readonly Dictionary<(PartyType, Guid), PartyLookupResponse> _parties = [];

    public PartyLookupResponse Add(
        PartyType partyType,
        string name = "Test Party",
        bool isActive = true,
        bool isArchived = false)
    {
        var id = Guid.NewGuid();

        var party = new PartyLookupResponse(
            partyType,
            id,
            $"P-{id.ToString("N")[..8]}",
            name,
            isActive,
            isArchived);

        _parties[(partyType, id)] = party;

        return party;
    }

    public Task<PartyLookupResponse?> FindAsync(
        PartyType partyType,
        Guid partyId,
        CancellationToken cancellationToken = default)
    {
        _parties.TryGetValue((partyType, partyId), out var party);

        return Task.FromResult(party);
    }

    public Task<IReadOnlyList<PartyLookupResponse>> FindManyAsync(
        IReadOnlyCollection<PartyKey> keys,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keys);

        IReadOnlyList<PartyLookupResponse> found = keys
            .Select(key => _parties.GetValueOrDefault((key.PartyType, key.PartyId)))
            .OfType<PartyLookupResponse>()
            .ToList();

        return Task.FromResult(found);
    }
}
