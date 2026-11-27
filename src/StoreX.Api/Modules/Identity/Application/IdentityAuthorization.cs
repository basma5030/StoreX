namespace StoreX.Api.Modules.Identity.Application;

public static class IdentityAuthorization
{
    public const string AdminOnly = "AdminOnly";

    public const string PermissionPrefix = "Permission:";

    public static string HasPermission(string permissionCode)
    {
        return $"{PermissionPrefix}{permissionCode}";
    }
}

