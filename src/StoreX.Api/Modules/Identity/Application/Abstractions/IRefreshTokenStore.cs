using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Modules.Identity.Application.Abstractions;

public interface IRefreshTokenStore
{
    void Add(RefreshToken refreshToken);

    Task<RefreshToken?> FindByHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default);

    Task<RefreshToken?> FindByHashForUpdateAsync(
        string tokenHash,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RefreshToken>> GetUnrevokedByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RefreshToken>> GetUnrevokedByUserIdIncludingDeletedAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
