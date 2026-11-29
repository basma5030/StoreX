namespace StoreX.Api.Modules.Identity.Application.Abstractions;

public interface IIdentityTransactionScope : IAsyncDisposable
{
    Task CommitAsync(
        CancellationToken cancellationToken = default);
}
