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
