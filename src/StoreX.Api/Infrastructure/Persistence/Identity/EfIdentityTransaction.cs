using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Infrastructure.Persistence;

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
