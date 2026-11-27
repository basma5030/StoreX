
namespace StoreX.Api.Modules.Identity.Contracts;

public interface IModulePermissions
{
    string ModuleName { get; }

    IReadOnlyCollection<ModulePermission> GetPermissions();
}

public sealed record ModulePermission(
    string Code,
    string Description);
