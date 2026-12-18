using Microsoft.AspNetCore.Authorization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace StoreX.Tests.Identity;

public sealed class IdentityEndpointAuthorizationTests
{
    private static readonly (string Route, string Method, string Policy)[] ExpectedUserPolicies =
    [
        ("/api/identity/users", "POST", "Permission:Users.Create"),
        ("/api/identity/users/{userId:guid}", "GET", "Permission:Users.Read"),
        ("/api/identity/users/{userId:guid}", "PUT", "Permission:Users.Update"),
        ("/api/identity/users/{userId:guid}/deactivate", "PUT", "Permission:Users.Update"),
        ("/api/identity/users/{userId:guid}/activate", "PUT", "Permission:Users.Update"),
        ("/api/identity/users/{userId:guid}", "DELETE", "Permission:Users.Archive"),
        ("/api/identity/users/{userId:guid}/restore", "PUT", "Permission:Users.Restore"),
        ("/api/identity/users", "GET", "Permission:Users.Read"),
        ("/api/identity/users/{userId:guid}/roles/{roleName}", "PUT", "Permission:Roles.Manage"),
        ("/api/identity/users/{userId:guid}/roles/{roleName}", "DELETE", "Permission:Roles.Manage"),
        ("/api/identity/users/{userId:guid}/roles", "GET", "Permission:Roles.Manage"),
        ("/api/identity/users/permissions", "GET", "Permission:Permissions.Manage"),
        ("/api/identity/users/roles/{roleId:guid}/permissions/{permissionId:guid}", "POST", "Permission:Permissions.Manage"),
        ("/api/identity/users/roles/{roleId:guid}/permissions/{permissionId:guid}", "DELETE", "Permission:Permissions.Manage"),
        ("/api/identity/users/roles/{roleId:guid}/permissions", "GET", "Permission:Permissions.Manage")
    ];

    [Fact]
    public void EveryUserManagementEndpoint_ShouldRequireItsSpecificPermission()
    {
        using var factory = new StoreXApiFactory();

        var endpoints = GetEndpoints(factory)
            .Where(endpoint => Normalize(endpoint.RoutePattern.RawText)
                .StartsWith("/api/identity/users", StringComparison.Ordinal))
            .ToArray();

        Assert.Equal(ExpectedUserPolicies.Length, endpoints.Length);

        foreach (var expected in ExpectedUserPolicies)
        {
            var endpoint = Assert.Single(
                endpoints,
                endpoint =>
                    Normalize(endpoint.RoutePattern.RawText) == expected.Route &&
                    endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?
                        .HttpMethods.Contains(expected.Method) == true);

            Assert.Contains(
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
                metadata => metadata.Policy == expected.Policy);
        }
    }

    [Fact]
    public async Task AccessTokenIssuedBeforeDeactivateAndReactivate_ShouldRemainInvalid()
    {
        using var factory = new StoreXApiFactory();
        var authenticated = await StoreXTestClient
            .CreateAuthenticatedClientWithTokensAsync(factory);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider
                .GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<
                    StoreX.Api.Modules.Identity.Domain.ApplicationUser>>();
            var user = await userManager.FindByIdAsync(authenticated.UserId.ToString());
            Assert.NotNull(user);

            user.IsActive = false;
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            Assert.True((await userManager.UpdateAsync(user)).Succeeded);

            user.IsActive = true;
            Assert.True((await userManager.UpdateAsync(user)).Succeeded);
        }

        var response = await authenticated.Client.GetAsync("/api/identity/users");

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AccessToken_WhenAssignedRoleBecomesInactive_ShouldBeRejected()
    {
        using var factory = new StoreXApiFactory();
        var authenticated = await StoreXTestClient
            .CreateAuthenticatedClientWithTokensAsync(factory);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var roleManager = scope.ServiceProvider
                .GetRequiredService<Microsoft.AspNetCore.Identity.RoleManager<
                    StoreX.Api.Modules.Identity.Domain.ApplicationRole>>();
            var adminRole = await roleManager.FindByNameAsync(
                StoreX.Api.Modules.Identity.Domain.IdentityRoles.Admin);
            Assert.NotNull(adminRole);

            adminRole.IsActive = false;
            Assert.True((await roleManager.UpdateAsync(adminRole)).Succeeded);
        }

        var response = await authenticated.Client.GetAsync("/api/identity/users");

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public void LoginRefreshAndRevokeEndpoints_ShouldAllowAnonymous()
    {
        using var factory = new StoreXApiFactory();

        var endpoints = GetEndpoints(factory)
            .Where(endpoint => Normalize(endpoint.RoutePattern.RawText)
                .StartsWith("/api/identity/", StringComparison.Ordinal))
            .Where(endpoint => !Normalize(endpoint.RoutePattern.RawText)
                .StartsWith("/api/identity/users", StringComparison.Ordinal))
            .ToArray();

        var expected = new[]
        {
            (Route: "/api/identity/login", Method: "POST"),
            (Route: "/api/identity/refresh", Method: "POST"),
            (Route: "/api/identity/revoke", Method: "POST")
        };

        Assert.Equal(expected.Length, endpoints.Length);

        foreach (var item in expected)
        {
            var endpoint = Assert.Single(
                endpoints,
                endpoint =>
                    Normalize(endpoint.RoutePattern.RawText) == item.Route &&
                    endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?
                        .HttpMethods.Contains(item.Method) == true);

            Assert.NotNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        }
    }

    [Fact]
    public async Task SystemAdmin_WithInactiveOrMissingAssignedBranch_ShouldKeepAccess()
    {
        using var factory = new StoreXApiFactory();
        var authenticated = await StoreXTestClient
            .CreateAuthenticatedClientWithTokensAsync(factory);

        string userName;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider
                .GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<
                    StoreX.Api.Modules.Identity.Domain.ApplicationUser>>();
            var user = await userManager.FindByIdAsync(authenticated.UserId.ToString());
            Assert.NotNull(user);

            userName = user.UserName!;
            user.BranchId = Guid.NewGuid();
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            Assert.True((await userManager.UpdateAsync(user)).Succeeded);
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var authenticationService = scope.ServiceProvider
                .GetRequiredService<StoreX.Api.Modules.Identity.Application.AuthenticationService>();
            var login = await authenticationService.LoginAsync(
                new StoreX.Api.Modules.Identity.Application.LoginRequest(
                    userName,
                    "StrongPassword123!"));

            Assert.True(login.IsSuccess);
            Assert.NotNull(login.Value);
            authenticated.Client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue(
                    "Bearer",
                    login.Value.AccessToken);
        }

        var response = await authenticated.Client.GetAsync("/api/identity/users");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task IdentityEndpoints_WithMissingRequiredFields_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync(
            "/api/identity/login",
            new { userName = (string?)null, password = (string?)null });
        var refresh = await client.PostAsJsonAsync(
            "/api/identity/refresh",
            new { refreshToken = (string?)null });
        var revoke = await client.PostAsJsonAsync(
            "/api/identity/revoke",
            new { refreshToken = " " });

        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, refresh.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, revoke.StatusCode);
    }

    [Theory]
    [InlineData("/api/identity/login", "login")]
    [InlineData("/api/identity/refresh", "token")]
    [InlineData("/api/identity/revoke", "token")]
    public void AnonymousTokenEndpoints_ShouldBeRateLimited(string route, string expectedPolicy)
    {
        using var factory = new StoreXApiFactory();

        var endpoint = Assert.Single(
            GetEndpoints(factory),
            endpoint => Normalize(endpoint.RoutePattern.RawText) == route);

        var rateLimiting = endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>();
        Assert.NotNull(rateLimiting);
        Assert.Equal(expectedPolicy, rateLimiting.PolicyName);
    }

    private static RouteEndpoint[] GetEndpoints(StoreXApiFactory factory) =>
        factory.Services
            .GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .ToArray();

    private static string Normalize(string? route) =>
        (route ?? string.Empty).TrimEnd('/');
}
