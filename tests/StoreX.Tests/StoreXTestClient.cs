using System.Net.Http.Headers;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Identity.Application;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Modules.Organization.Domain;

namespace StoreX.Tests;

public sealed record AuthenticatedTestClient(
    HttpClient Client,
    string RefreshToken,
    Guid UserId);

public static class StoreXTestClient
{
    public static async Task<HttpClient> CreateAuthenticatedClientAsync(
        StoreXApiFactory factory,
        IReadOnlyCollection<string>? removedPermissions = null)
    {
        var authenticated = await CreateAuthenticatedClientWithTokensAsync(
            factory,
            removedPermissions);
        return authenticated.Client;
    }

    public static async Task<AuthenticatedTestClient> CreateAuthenticatedClientWithTokensAsync(
        StoreXApiFactory factory,
        IReadOnlyCollection<string>? removedPermissions = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = services.GetRequiredService<RoleManager<ApplicationRole>>();

        var adminRole = await roleManager.FindByNameAsync(IdentityRoles.Admin);
        if (adminRole is null)
        {
            adminRole = new ApplicationRole(IdentityRoles.Admin);
            var roleResult = await roleManager.CreateAsync(adminRole);
            if (!roleResult.Succeeded)
                throw new InvalidOperationException("Could not create test Admin role.");
        }

        var user = new ApplicationUser
        {
            UserName = $"test-admin-{Guid.NewGuid():N}",
            Email = $"test-admin-{Guid.NewGuid():N}@storex.test",
            DisplayName = "Integration Test Admin",
            IsActive = true
        };

        var createResult = await userManager.CreateAsync(
            user,
            "StrongPassword123!");
        if (!createResult.Succeeded)
        {
            throw new InvalidOperationException(
                string.Join("; ", createResult.Errors.Select(error => error.Description)));
        }

        var assignRoleResult = await userManager.AddToRoleAsync(
            user,
            IdentityRoles.Admin);
        if (!assignRoleResult.Succeeded)
        {
            throw new InvalidOperationException(
                string.Join("; ", assignRoleResult.Errors.Select(error => error.Description)));
        }

        if (removedPermissions is { Count: > 0 })
        {
            var dbContext = services.GetRequiredService<StoreXDbContext>();
            var assignments = await dbContext.RolePermissions
                .Where(rolePermission =>
                    rolePermission.RoleId == adminRole.Id &&
                    removedPermissions.Contains(rolePermission.Permission.Code))
                .ToListAsync();

            dbContext.RolePermissions.RemoveRange(assignments);
            await dbContext.SaveChangesAsync();
        }

        var authenticationService =
            services.GetRequiredService<AuthenticationService>();

        var login = await authenticationService.LoginAsync(
            new LoginRequest(user.UserName!, "StrongPassword123!"));

        if (login.IsFailure || login.Value is null)
            throw new InvalidOperationException("Could not log in test Admin user.");

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", login.Value.AccessToken);

        return new AuthenticatedTestClient(
            client,
            login.Value.RefreshToken,
            user.Id);
    }
}
