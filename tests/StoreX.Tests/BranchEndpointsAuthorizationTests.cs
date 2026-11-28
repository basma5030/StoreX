using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Identity.Application;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Modules.Organization.Domain;
using StoreX.Api.Modules.Organization.Entities;

namespace StoreX.Tests;

public sealed class BranchEndpointsAuthorizationTests
{
    [Fact]
    public async Task AnonymousRequest_ShouldNotReadBranches()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/branches");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AuthenticatedUserWithoutBranchReadPermission_ShouldBeForbidden()
    {
        using var factory = new StoreXApiFactory();
        using var client = await CreateEmployeeClientAsync(factory);

        var response = await client.GetAsync("/api/branches");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("POST", "/api/branches")]
    [InlineData("GET", "/api/branches")]
    [InlineData("GET", "/api/branches/00000000-0000-0000-0000-000000000001")]
    [InlineData("PUT", "/api/branches/00000000-0000-0000-0000-000000000001")]
    [InlineData("PATCH", "/api/branches/00000000-0000-0000-0000-000000000001/status")]
    [InlineData("DELETE", "/api/branches/00000000-0000-0000-0000-000000000001")]
    public async Task EveryBranchEndpoint_ShouldRequireItsSpecificPermission(
        string method,
        string path)
    {
        using var factory = new StoreXApiFactory();
        using var client = await CreateEmployeeClientAsync(factory);

        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }


    [Fact]
    public void EveryBranchEndpoint_ShouldRequireItsExactPermissionPolicy()
    {
        using var factory = new StoreXApiFactory();

        var expected = new[]
        {
            (Route: "/api/branches", Method: "POST", Policy: "Permission:Branches.Create"),
            (Route: "/api/branches", Method: "GET", Policy: "Permission:Branches.Read"),
            (Route: "/api/branches/{id:guid}", Method: "GET", Policy: "Permission:Branches.Read"),
            (Route: "/api/branches/{id:guid}", Method: "PUT", Policy: "Permission:Branches.Update"),
            (Route: "/api/branches/{id:guid}/status", Method: "PATCH", Policy: "Permission:Branches.Update"),
            (Route: "/api/branches/{id:guid}", Method: "DELETE", Policy: "Permission:Branches.Archive")
        };

        var endpoints = factory.Services
            .GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => (endpoint.RoutePattern.RawText ?? string.Empty)
                .StartsWith("/api/branches", StringComparison.Ordinal))
            .ToArray();

        Assert.Equal(expected.Length, endpoints.Length);

        foreach (var item in expected)
        {
            var endpoint = Assert.Single(
                endpoints,
                endpoint =>
                    string.Equals(
                        (endpoint.RoutePattern.RawText ?? string.Empty).TrimEnd('/'),
                        item.Route,
                        StringComparison.Ordinal) &&
                    endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?
                        .HttpMethods.Contains(item.Method) == true);

            Assert.Contains(
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
                metadata => metadata.Policy == item.Policy);
        }
    }

    private static async Task<HttpClient> CreateEmployeeClientAsync(
        StoreXApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var dbContext = services.GetRequiredService<StoreXDbContext>();
        var roleManager = services.GetRequiredService<RoleManager<ApplicationRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

        var employeeRole = await roleManager.FindByNameAsync(IdentityRoles.Employee);
        if (employeeRole is null)
        {
            var roleResult = await roleManager.CreateAsync(
                new ApplicationRole(IdentityRoles.Employee));
            if (!roleResult.Succeeded)
                throw new InvalidOperationException("Could not create test Employee role.");
        }

        var branch = new Branch(
            $"AUTH-{Guid.NewGuid():N}"[..13],
            "Authorization Test Branch",
            "Authorization Test Address");
        dbContext.Branches.Add(branch);
        await dbContext.SaveChangesAsync();

        var user = new ApplicationUser
        {
            UserName = $"test-employee-{Guid.NewGuid():N}",
            Email = $"test-employee-{Guid.NewGuid():N}@storex.test",
            DisplayName = "Integration Test Employee",
            BranchId = branch.Id,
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
            IdentityRoles.Employee);
        if (!assignRoleResult.Succeeded)
        {
            throw new InvalidOperationException(
                string.Join("; ", assignRoleResult.Errors.Select(error => error.Description)));
        }

        var authenticationService =
            services.GetRequiredService<AuthenticationService>();
        var login = await authenticationService.LoginAsync(
            new LoginRequest(user.UserName!, "StrongPassword123!"));

        if (login.IsFailure || login.Value is null)
            throw new InvalidOperationException("Could not log in test Employee user.");

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", login.Value.AccessToken);

        return client;
    }
}
