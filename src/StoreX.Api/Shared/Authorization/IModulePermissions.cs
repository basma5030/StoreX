namespace StoreX.Api.Shared.Authorization;

/// <summary>
/// A module-owned contribution to the application's central permission catalog.
/// Modules implement this contract without depending on Identity.
/// </summary>
public interface IModulePermissions
{
    string ModuleName { get; }

    IReadOnlyCollection<ModulePermission> GetPermissions();
}

public sealed record ModulePermission(
    string Code,
    string Description);
