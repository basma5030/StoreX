using StoreX.Api.Modules.Identity.Contracts;
using StoreX.Api.Modules.Organization.Domain;

namespace StoreX.Api.Modules.Organization.Seeding;

public sealed class OrganizationModulePermissions : IModulePermissions
{
    public string ModuleName => "Organization";

    public IReadOnlyCollection<ModulePermission> GetPermissions()
    {
        return
        [
            new ModulePermission(OrganizationPermissions.BranchesRead, "Read branches"),
            new ModulePermission(OrganizationPermissions.BranchesCreate, "Create branches"),
            new ModulePermission(OrganizationPermissions.BranchesUpdate, "Update branch details and status"),
            new ModulePermission(OrganizationPermissions.BranchesArchive, "Archive branches")
        ];
    }
}
