using Microsoft.AspNetCore.Identity;

namespace StoreX.Api.Modules.Identity.Domain;

public sealed class ApplicationRole : IdentityRole<Guid>
{
    public bool IsActive { get; set; } = true;
    public ICollection<RolePermission> RolePermissions { get; set; }
    = new List<RolePermission>();

    public ApplicationRole()
    {
    }

    public ApplicationRole(string roleName) : base(roleName)
    {
    }
}
