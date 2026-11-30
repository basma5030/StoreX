using System.Data;

namespace StoreX.Api.Modules.Identity.Application.Abstractions;

public interface IIdentityTransaction
{
    Task<IIdentityTransactionScope> BeginAsync(
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default);

    Task AcquireApplicationLockAsync(
        string resource,
        CancellationToken cancellationToken = default);
}
