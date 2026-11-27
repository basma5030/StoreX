using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Modules.Identity.Application;

public sealed class PermissionAuthorizationHandler
    : AuthorizationHandler<PermissionRequirement>
{
    private readonly StoreXDbContext _dbContext;

    public PermissionAuthorizationHandler(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        var userIdValue = context.User
            .FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

        if (!Guid.TryParse(userIdValue, out var userId))
            return;
        var isActiveUser = await _dbContext.Users
    .AnyAsync(user => user.Id == userId && user.IsActive);

        if (!isActiveUser)
            return;

        var hasPermission = await _dbContext.UserRoles
    .Where(userRole => userRole.UserId == userId)
    .Join(
        _dbContext.Roles,
        userRole => userRole.RoleId,
        role => role.Id,
        (userRole, role) => new { userRole, role })
    .Where(x => x.role.IsActive)
    .Join(
        _dbContext.RolePermissions,
        x => x.role.Id,
        rolePermission => rolePermission.RoleId,
        (x, rolePermission) => rolePermission)
    .AnyAsync(rolePermission =>
        rolePermission.Permission.Code == requirement.PermissionCode);

        if (hasPermission)
            context.Succeed(requirement);
    }
}
