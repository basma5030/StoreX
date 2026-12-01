using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Parties.Domain;

namespace StoreX.Api.Modules.Parties.Application;

/// <summary>
/// Read-only party lookups for other modules.
/// Archived and inactive parties are returned with their flags set.
/// </summary>
public sealed class PartyLookup : IPartyLookup
{
    private readonly StoreXDbContext _dbContext;

    public PartyLookup(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<PartyLookupResponse?> FindAsync(
        PartyType partyType,
        Guid partyId,
        CancellationToken cancellationToken = default)
    {
        var found = await QueryAsync(
            partyType,
            new List<Guid> { partyId },
            cancellationToken);

        return found.FirstOrDefault();
    }

    public async Task<IReadOnlyList<PartyLookupResponse>> FindManyAsync(
        IReadOnlyCollection<PartyKey> keys,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var distinctKeys = keys.Distinct().ToList();

        var found = new Dictionary<(PartyType, Guid), PartyLookupResponse>();

        foreach (var group in distinctKeys.GroupBy(key => key.PartyType))
        {
            var ids = group.Select(key => key.PartyId).ToList();

            var parties = await QueryAsync(
                group.Key, ids, cancellationToken);

            foreach (var party in parties)
                found[(party.PartyType, party.Id)] = party;
        }

        // Keep the order of the requested keys; missing parties are skipped.
        return distinctKeys
            .Select(key => found.GetValueOrDefault((key.PartyType, key.PartyId)))
            .OfType<PartyLookupResponse>()
            .ToList();
    }

    private async Task<List<PartyLookupResponse>> QueryAsync(
        PartyType partyType,
        List<Guid> ids,
        CancellationToken cancellationToken)
    {
        return partyType switch
        {
            PartyType.Customer => await QueryCoreAsync(
                _dbContext.Customers, ids, cancellationToken),

            PartyType.Supplier => await QueryCoreAsync(
                _dbContext.Suppliers, ids, cancellationToken),

            _ => throw new ArgumentOutOfRangeException(nameof(partyType))
        };
    }

    private static async Task<List<PartyLookupResponse>> QueryCoreAsync<TParty>(
        DbSet<TParty> set,
        List<Guid> ids,
        CancellationToken cancellationToken)
        where TParty : Party
    {
        // Load the rows first: PartyType is computed, so it cannot be
        // translated into SQL inside a projection.
        var parties = await set
            .AsNoTracking()
            .Where(party => ids.Contains(party.Id))
            .ToListAsync(cancellationToken);

        return parties
            .Select(party => new PartyLookupResponse(
                party.PartyType,
                party.Id,
                party.Code,
                party.Name,
                party.IsActive,
                party.IsArchived))
            .ToList();
    }
}
