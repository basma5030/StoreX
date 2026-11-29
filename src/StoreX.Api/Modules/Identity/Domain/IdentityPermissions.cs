namespace StoreX.Api.Modules.Identity.Domain;

public static class IdentityPermissions
{
    public const string UsersRead = "Users.Read";
    public const string UsersCreate = "Users.Create";
    public const string UsersUpdate = "Users.Update";
    public const string UsersArchive = "Users.Archive";
    public const string UsersRestore = "Users.Restore";

    public const string RolesManage = "Roles.Manage";
    public const string PermissionsManage = "Permissions.Manage";

    public static readonly string[] All =
    {
        UsersRead,
        UsersCreate,
        UsersUpdate,
        UsersArchive,
        UsersRestore,
        RolesManage,
        PermissionsManage
    };
}
