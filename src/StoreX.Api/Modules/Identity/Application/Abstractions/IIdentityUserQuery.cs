using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Modules.Identity.Application.Abstractions;

public interface IIdentityUserQuery
{
    Task<IReadOnlyList<UserResponse>> GetAllActiveAsync(
        Guid? branchId,
        bool includeAllBranches,
        CancellationToken cancellationToken = default);

    Task<ApplicationUser?> FindIncludingDeletedAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<int> CountActiveAdminsAsync(
        CancellationToken cancellationToken = default);
}
