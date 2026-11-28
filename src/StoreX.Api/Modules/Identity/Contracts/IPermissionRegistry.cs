namespace StoreX.Api.Modules.Identity.Contracts;

public interface IPermissionRegistry
{
    IReadOnlyCollection<ModulePermission> GetAllPermissions();
}
