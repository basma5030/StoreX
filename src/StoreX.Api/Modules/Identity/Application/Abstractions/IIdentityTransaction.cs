using System.Data;

namespace StoreX.Api.Shared;

public interface IIdentityTransaction
{
    Task<IIdentityTransactionScope> BeginAsync(
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default);

    Task AcquireApplicationLockAsync(
        string resource,
        CancellationToken cancellationToken = default);
}
