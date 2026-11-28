using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Infrastructure.Persistence.Identity;

public sealed class EfIdentityTransaction : IIdentityTransaction
{
    private readonly StoreXDbContext _dbContext;

    public EfIdentityTransaction(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IIdentityTransactionScope> BeginAsync(
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default)
    {
        var transaction = await _dbContext.Database.BeginTransactionAsync(
            isolationLevel,
            cancellationToken);

        return new EfIdentityTransactionScope(transaction);
    }

    public async Task AcquireApplicationLockAsync(
        string resource,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);

        if (!_dbContext.Database.IsSqlServer())
            return;

        if (string.Equals(
                resource,
                "StoreX:LastActiveAdmin",
                StringComparison.Ordinal))
        {
            // Serialize every last-Admin-sensitive operation on the single
            // seeded Admin role row. UPDLOCK + HOLDLOCK retains the lock until
            // the surrounding transaction commits or rolls back.
            var adminRole = await _dbContext.Roles
                .FromSqlInterpolated(
                    $"SELECT * FROM [identity].[Roles] WITH (UPDLOCK, HOLDLOCK) WHERE [NormalizedName] = {IdentityRoles.Admin.ToUpperInvariant()}")
                .AsNoTracking()
                .SingleOrDefaultAsync(cancellationToken);

            if (adminRole is null)
            {
                throw new InvalidOperationException(
                    "The Admin role must exist before last-administrator operations can run.");
            }

            return;
        }

        await _dbContext.Database.ExecuteSqlInterpolatedAsync(
            $@"DECLARE @lockResult int;
EXEC @lockResult = sp_getapplock
    @Resource = {resource},
    @LockMode = N'Exclusive',
    @LockOwner = N'Transaction',
    @LockTimeout = 15000;
IF @lockResult < 0
    THROW 51000, 'Failed to acquire the StoreX application lock.', 1;",
            cancellationToken);
    }

    private sealed class EfIdentityTransactionScope
        : IIdentityTransactionScope
    {
        private readonly IDbContextTransaction _transaction;

        public EfIdentityTransactionScope(
            IDbContextTransaction transaction)
        {
            _transaction = transaction;
        }

        public Task CommitAsync(
            CancellationToken cancellationToken = default)
        {
            return _transaction.CommitAsync(cancellationToken);
        }

        public ValueTask DisposeAsync()
        {
            return _transaction.DisposeAsync();
        }
    }
}
