namespace StoreX.Api.Shared;

public static class PermissionPolicy
{
    public const string Prefix = "Permission:";

    public static string HasPermission(string permissionCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);
        return $"{Prefix}{permissionCode}";
    }
}
