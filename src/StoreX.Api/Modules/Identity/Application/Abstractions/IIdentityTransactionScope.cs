namespace StoreX.Api.Shared;

public interface IIdentityTransactionScope : IAsyncDisposable
{
    Task CommitAsync(
        CancellationToken cancellationToken = default);
}
