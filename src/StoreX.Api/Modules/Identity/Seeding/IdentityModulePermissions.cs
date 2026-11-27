
using StoreX.Api.Modules.Identity.Contracts;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Modules.Identity.Seeding;

public sealed class IdentityModulePermissions : IModulePermissions
{
    public string ModuleName => "Identity";

    public IReadOnlyCollection<ModulePermission> GetPermissions()
    {
        return new[]
        {
            new ModulePermission(IdentityPermissions.UsersRead, "Read users"),
            new ModulePermission(IdentityPermissions.UsersCreate, "Create users"),
            new ModulePermission(IdentityPermissions.UsersUpdate, "Update users"),
            new ModulePermission(IdentityPermissions.UsersArchive, "Archive users"),
            new ModulePermission(IdentityPermissions.UsersRestore, "Restore users"),
            new ModulePermission(IdentityPermissions.RolesManage, "Manage roles"),
            new ModulePermission(IdentityPermissions.PermissionsManage, "Manage permissions")
        };
    }
}

