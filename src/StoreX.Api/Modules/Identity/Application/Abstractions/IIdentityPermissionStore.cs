using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Modules.Identity.Application.Abstractions;

public interface IIdentityPermissionStore
{
    Task<IReadOnlyList<Permission>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<Permission?> GetByIdAsync(
        Guid permissionId,
        CancellationToken cancellationToken = default);

    Task<bool> HasPermissionAsync(
        Guid userId,
        string permissionCode,
        CancellationToken cancellationToken = default);

    Task<bool> IsAssignedAsync(
        Guid roleId,
        Guid permissionId,
        CancellationToken cancellationToken = default);

    void AddToRole(Guid roleId, Guid permissionId);

    void RemoveFromRole(RolePermission rolePermission);

    Task<RolePermission?> GetRolePermissionAsync(
        Guid roleId,
        Guid permissionId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Permission>> GetByRoleIdAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
