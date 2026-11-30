using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Catalog.Contracts;

namespace StoreX.Api.Modules.Catalog.Application;

public sealed class PriceService : IPriceService
{
    private readonly StoreXDbContext _dbContext;

    public PriceService(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<PriceResponse?> GetPriceAtAsync(
        Guid itemId,
        DateTime atUtc,
        CancellationToken cancellationToken = default)
    {
       
        var price = await _dbContext.Prices
            .AsNoTracking()
            .Where(p => p.ItemId == itemId
                        && p.ValidFromUtc <= atUtc
                        && (p.ValidToUtc == null || p.ValidToUtc > atUtc))
            .OrderByDescending(p => p.ValidFromUtc)
            .FirstOrDefaultAsync(cancellationToken);

        if (price is null)
            return null;

        return new PriceResponse(
            price.ItemId,
            price.Amount,
            price.ValidFromUtc,
            price.ValidToUtc);
    }

    public async Task<IReadOnlyList<PriceResponse>> GetPricesAtAsync(
        IEnumerable<Guid> itemIds,
        DateTime atUtc,
        CancellationToken cancellationToken = default)
    {
        var itemIdList = itemIds.ToList();

        if (!itemIdList.Any())
            return Array.Empty<PriceResponse>();

        var prices = await _dbContext.Prices
            .AsNoTracking()
            .Where(p => itemIdList.Contains(p.ItemId)
                        && p.ValidFromUtc <= atUtc
                        && (p.ValidToUtc == null || p.ValidToUtc > atUtc))
            .ToListAsync(cancellationToken);

        var result = prices
            .GroupBy(p => p.ItemId)
            .Select(g => g.OrderByDescending(p => p.ValidFromUtc).First())
            .Select(p => new PriceResponse(p.ItemId, p.Amount, p.ValidFromUtc, p.ValidToUtc))
            .ToList();

        return result;
    }
}
