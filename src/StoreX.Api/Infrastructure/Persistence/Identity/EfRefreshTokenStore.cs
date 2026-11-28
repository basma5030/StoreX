using Microsoft.EntityFrameworkCore;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Infrastructure.Persistence;

namespace StoreX.Api.Infrastructure.Persistence.Identity;

public sealed class EfRefreshTokenStore : IRefreshTokenStore
{
    private readonly StoreXDbContext _dbContext;

    public EfRefreshTokenStore(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public void Add(RefreshToken refreshToken)
    {
        _dbContext.RefreshTokens.Add(refreshToken);
    }

    public Task<RefreshToken?> FindByHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.RefreshTokens
            .FirstOrDefaultAsync(
                token => token.TokenHash == tokenHash,
                cancellationToken);
    }

    public Task<RefreshToken?> FindByHashForUpdateAsync(
        string tokenHash,
        CancellationToken cancellationToken = default)
    {
        if (!_dbContext.Database.IsSqlServer())
            return FindByHashAsync(tokenHash, cancellationToken);

        // UPDLOCK serializes concurrent refresh attempts on the same token
        // before either request can rotate it.
        return _dbContext.RefreshTokens
            .FromSqlInterpolated(
                $"SELECT * FROM [identity].[RefreshTokens] WITH (UPDLOCK, ROWLOCK) WHERE [TokenHash] = {tokenHash}")
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshToken>> GetUnrevokedByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.RefreshTokens
            .Where(token =>
                token.UserId == userId &&
                token.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshToken>>
        GetUnrevokedByUserIdIncludingDeletedAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
    {
        return await _dbContext.RefreshTokens
            .IgnoreQueryFilters()
            .Where(token =>
                token.UserId == userId &&
                token.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
    }

    public Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        return _dbContext.SaveChangesAsync(cancellationToken);
    }
}
