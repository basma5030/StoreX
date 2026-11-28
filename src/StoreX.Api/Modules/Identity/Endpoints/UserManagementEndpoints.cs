
using Microsoft.AspNetCore.Mvc;
using StoreX.Api.Modules.Identity.Application;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Modules.Identity.Endpoints;

public static class UserManagementEndpoints
{
    public static IEndpointRouteBuilder MapUserManagementEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/identity/users")
            .WithTags("Identity - Users")
            .RequireAuthorization();

        // Create User
        group.MapPost("/", async (
            [FromBody] CreateUserRequest request,
            UserManagementService service) =>
        {
            var result = await service.CreateUserAsync(request);

            if (result.IsFailure)
                return Results.BadRequest(result.Error);

            return Results.Ok(result.Value);
        })
        .RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.UsersCreate));

        // Get User By Id
        group.MapGet("/{userId:guid}", async (
            Guid userId,
            UserManagementService service) =>
        {
            var result = await service.GetUserByIdAsync(userId);

            if (result.IsFailure)
                return Results.NotFound(result.Error);

            return Results.Ok(result.Value);
        })
.RequireAuthorization(
            IdentityAuthorization.HasPermission(IdentityPermissions.UsersRead));
        group.MapPut("/{userId:guid}", async (
    Guid userId,
    [FromBody] UpdateUserRequest request,
    UserManagementService service) =>
        {
            var result = await service.UpdateUserAsync(userId, request);

            if (result.IsFailure)
                return Results.BadRequest(result.Error);

            return Results.Ok(result.Value);
        })
.RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.UsersUpdate));
        group.MapPut("/{userId:guid}/deactivate", async (
    Guid userId,
    UserManagementService service) =>
        {
            var result = await service.DeactivateUserAsync(userId);

            if (result.IsFailure)
                return Results.BadRequest(result.Error);

            return Results.NoContent();
        })
.RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.UsersUpdate));
        group.MapPut("/{userId:guid}/activate", async (
    Guid userId,
    UserManagementService service) =>
        {
            var result = await service.ActivateUserAsync(userId);

            if (result.IsFailure)
                return Results.BadRequest(result.Error);

            return Results.NoContent();
        })
.RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.UsersUpdate));
        group.MapDelete("/{userId:guid}", async (
    Guid userId,
    UserManagementService service) =>
        {
            var result = await service.ArchiveUserAsync(userId);

            if (result.IsFailure)
                return Results.BadRequest(result.Error);

            return Results.NoContent();
        })
.RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.UsersArchive));
        group.MapPut("/{userId:guid}/restore", async (
    Guid userId,
    UserManagementService service) =>
        {
            var result = await service.RestoreUserAsync(userId);

            if (result.IsFailure)
                return Results.BadRequest(result.Error);

            return Results.NoContent();
        })
.RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.UsersRestore));
        group.MapGet("/", async (UserManagementService service) =>
        {
            var users = await service.GetUsersAsync();
            return Results.Ok(users);
        })
.RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.UsersRead));
        group.MapPut("/{userId:guid}/roles/{roleName}", async (
    Guid userId,
    string roleName,
    UserManagementService service) =>
        {
            var result = await service.AssignRoleAsync(userId, roleName);

            if (result.IsFailure)
                return Results.BadRequest(result.Error);

            return Results.NoContent();
        })
.RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.RolesManage));
        group.MapDelete("/{userId:guid}/roles/{roleName}", async (
    Guid userId,
    string roleName,
    UserManagementService service) =>
        {
            var result = await service.RemoveRoleAsync(userId, roleName);

            if (result.IsFailure)
                return Results.BadRequest(result.Error);

            return Results.NoContent();
        })
.RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.RolesManage));
        group.MapGet("/{userId:guid}/roles", async (
    Guid userId,
    UserManagementService service) =>
        {
            var roles = await service.GetUserRolesAsync(userId);

            return Results.Ok(roles);
        })
.RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.RolesManage));
        group.MapGet("/permissions", async (UserManagementService service) =>
        {
            var permissions = await service.GetPermissionsAsync();

            return Results.Ok(permissions);
        })
.RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.PermissionsManage));
        group.MapPost("/roles/{roleId:guid}/permissions/{permissionId:guid}", async (
    Guid roleId,
    Guid permissionId,
    UserManagementService service) =>
        {
            var result = await service.AssignPermissionToRoleAsync(
                roleId,
                permissionId);

            if (result.IsFailure)
                return Results.BadRequest(result.Error);

            return Results.NoContent();
        })
.RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.PermissionsManage));
        group.MapDelete(
    "/roles/{roleId:guid}/permissions/{permissionId:guid}",
    async (
        Guid roleId,
        Guid permissionId,
        UserManagementService service) =>
    {
        var result = await service.RemovePermissionFromRoleAsync(
            roleId,
            permissionId);

        if (result.IsFailure)
            return Results.BadRequest(result.Error);

        return Results.NoContent();
    })
    .RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.PermissionsManage));
        group.MapGet("/roles/{roleId:guid}/permissions", async (
    Guid roleId,
    UserManagementService service) =>
        {
            var permissions = await service.GetRolePermissionsAsync(roleId);

            return Results.Ok(permissions);
        })
.RequireAuthorization(
    IdentityAuthorization.HasPermission(IdentityPermissions.PermissionsManage));

        return app;
    }
}

