namespace StoreX.Api.Shared.Authorization;

/// <summary>
/// Read-only application-wide catalog of permissions contributed by modules.
/// </summary>
public interface IPermissionRegistry
{
    IReadOnlyCollection<ModulePermission> GetAllPermissions();
}
