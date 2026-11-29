using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Identity.Application;

public static class IdentityAuthorization
{
    public const string AdminOnly = "AdminOnly";
    public const string SecurityStampClaim = "security_stamp";

    public const string PermissionPrefix = PermissionPolicy.Prefix;

    public static string HasPermission(string permissionCode)
    {
        return PermissionPolicy.HasPermission(permissionCode);
    }
}
