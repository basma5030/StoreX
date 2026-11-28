using StoreX.Api.Modules.Identity.Contracts;

namespace StoreX.Api.Infrastructure.Authorization;

public sealed class PermissionRegistry : IPermissionRegistry
{
    private readonly IReadOnlyCollection<ModulePermission> _permissions;

    public PermissionRegistry(IEnumerable<IModulePermissions> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);

        var moduleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var permissionCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var permissions = new List<ModulePermission>();

        foreach (var module in modules)
        {
            if (module is null)
                throw new InvalidOperationException("A permission module registration cannot be null.");

            if (string.IsNullOrWhiteSpace(module.ModuleName))
                throw new InvalidOperationException("Every permission module must have a name.");

            if (!moduleNames.Add(module.ModuleName.Trim()))
            {
                throw new InvalidOperationException(
                    $"Permission module '{module.ModuleName}' is registered more than once.");
            }

            var modulePermissions = module.GetPermissions()
                ?? throw new InvalidOperationException(
                    $"Permission module '{module.ModuleName}' returned a null permission collection.");

            foreach (var permission in modulePermissions)
            {
                if (permission is null ||
                    string.IsNullOrWhiteSpace(permission.Code) ||
                    string.IsNullOrWhiteSpace(permission.Description))
                {
                    throw new InvalidOperationException(
                        $"Permission module '{module.ModuleName}' contains an invalid permission.");
                }

                if (!permissionCodes.Add(permission.Code.Trim()))
                {
                    throw new InvalidOperationException(
                        $"Permission code '{permission.Code}' is registered more than once.");
                }

                permissions.Add(permission);
            }
        }

        _permissions = permissions.AsReadOnly();
    }

    public IReadOnlyCollection<ModulePermission> GetAllPermissions()
    {
        return _permissions;
    }
}
