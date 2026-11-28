using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Identity.Contracts;

namespace StoreX.Api.Infrastructure.Persistence.Identity;

public sealed class EfUserLookup : IUserLookup
{
    private readonly StoreXDbContext _dbContext;

    public EfUserLookup(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<string?> GetDisplayNameAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => user.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
            return new Dictionary<Guid, string>();

        return await _dbContext.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .Select(user => new
            {
                user.Id,
                user.DisplayName
            })
            .ToDictionaryAsync(
                user => user.Id,
                user => user.DisplayName,
                cancellationToken);
    }
}
