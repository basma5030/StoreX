using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using StoreX.Api.Modules.Identity.Application.Abstractions;

namespace StoreX.Api.Modules.Identity.Application;

public sealed class PermissionAuthorizationHandler
    : AuthorizationHandler<PermissionRequirement>
{
    private readonly IIdentityPermissionStore _permissionStore;

    public PermissionAuthorizationHandler(
        IIdentityPermissionStore permissionStore)
    {
        _permissionStore = permissionStore;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        var userIdValue = context.User
            .FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (!Guid.TryParse(userIdValue, out var userId))
            return;

        var hasPermission = await _permissionStore.HasPermissionAsync(
            userId,
            requirement.PermissionCode);

        if (hasPermission)
            context.Succeed(requirement);
    }
}
