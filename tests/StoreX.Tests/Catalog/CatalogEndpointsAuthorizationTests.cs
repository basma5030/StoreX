using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Identity.Application;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Modules.Organization.Entities;

namespace StoreX.Tests.Catalog;

public sealed class CatalogEndpointsAuthorizationTests
{
    private static readonly (string Route, string Method, string Policy)[] ExpectedPolicies =
    [
        ("/api/categories", "POST", "Permission:Categories.Create"),
        ("/api/categories", "GET", "Permission:Categories.Read"),
        ("/api/categories/{id:guid}", "GET", "Permission:Categories.Read"),
        ("/api/categories/{id:guid}", "PUT", "Permission:Categories.Update"),
        ("/api/categories/{id:guid}", "DELETE", "Permission:Categories.Archive"),

        ("/api/units", "POST", "Permission:Units.Create"),
        ("/api/units", "GET", "Permission:Units.Read"),
        ("/api/units/{id:guid}", "GET", "Permission:Units.Read"),
        ("/api/units/{id:guid}", "PUT", "Permission:Units.Update"),
        ("/api/units/{id:guid}", "DELETE", "Permission:Units.Archive"),

        ("/api/items", "POST", "Permission:Items.Create"),
        ("/api/items", "GET", "Permission:Items.Read"),
        ("/api/items/{id:guid}", "GET", "Permission:Items.Read"),
        ("/api/items/{id:guid}", "PUT", "Permission:Items.Update"),
        ("/api/items/{id:guid}", "DELETE", "Permission:Items.Archive"),

        ("/api/price-proposals", "POST", "Permission:PriceProposals.Create"),
        ("/api/price-proposals", "GET", "Permission:PriceProposals.Read"),
        ("/api/price-proposals/{id:guid}", "GET", "Permission:PriceProposals.Read"),
        ("/api/price-proposals/{id:guid}/approve", "POST", "Permission:PriceProposals.Approve"),
        ("/api/price-proposals/{id:guid}/reject", "POST", "Permission:PriceProposals.Reject"),
        ("/api/price-proposals/{id:guid}/cancel", "POST", "Permission:PriceProposals.Cancel")
    ];

    [Fact]
    public void EveryCatalogEndpoint_ShouldRequireItsExactPermissionPolicy()
    {
        using var factory = new StoreXApiFactory();

        var endpoints = GetEndpoints(factory)
            .Where(endpoint => Normalize(endpoint.RoutePattern.RawText)
                .StartsWith("/api/categories", StringComparison.Ordinal) ||
                Normalize(endpoint.RoutePattern.RawText)
                .StartsWith("/api/units", StringComparison.Ordinal) ||
                Normalize(endpoint.RoutePattern.RawText)
                .StartsWith("/api/items", StringComparison.Ordinal) ||
                Normalize(endpoint.RoutePattern.RawText)
                .StartsWith("/api/price-proposals", StringComparison.Ordinal))
            .ToArray();

        Assert.Equal(ExpectedPolicies.Length, endpoints.Length);

        foreach (var expected in ExpectedPolicies)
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
    public async Task EmployeeWithoutCatalogPermissions_ShouldBeForbiddenFromCatalogReads()
    {
        using var factory = new StoreXApiFactory();
        using var client = await CreateEmployeeClientAsync(factory);

        foreach (var endpoint in ExpectedPolicies)
        {
            using var response = await SendEndpointRequestAsync(
                client, endpoint.Route, endpoint.Method);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task EmployeeWithCatalogReadPermissions_ShouldReadAllCatalogResources()
    {
        using var factory = new StoreXApiFactory();
        using var client = await CreateEmployeeClientAsync(
            factory,
            "Categories.Read",
            "Units.Read",
            "Items.Read",
            "PriceProposals.Read");

        var routes = new[]
        {
            "/api/categories",
            "/api/units",
            "/api/items",
            "/api/price-proposals"
        };

        foreach (var route in routes)
        {
            var response = await client.GetAsync(route);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }


    public static IEnumerable<object[]> EndpointPermissionCases =>
        ExpectedPolicies.Select(endpoint => new object[]
        {
            endpoint.Route,
            endpoint.Method,
            endpoint.Policy["Permission:".Length..]
        });

    [Fact]
    public async Task UnauthenticatedCaller_ShouldReceiveUnauthorizedFromEveryCatalogEndpoint()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        foreach (var endpoint in ExpectedPolicies)
        {
            using var response = await SendEndpointRequestAsync(
                client, endpoint.Route, endpoint.Method);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Theory]
    [MemberData(nameof(EndpointPermissionCases))]
    public async Task EmployeeWithOnlyRequiredPermission_ShouldPassAuthorization(
        string route,
        string method,
        string permissionCode)
    {
        using var factory = new StoreXApiFactory();
        using var client = await CreateEmployeeClientAsync(factory, permissionCode);

        using var response = await SendEndpointRequestAsync(client, route, method);

        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendEndpointRequestAsync(
        HttpClient client,
        string routeTemplate,
        string method)
    {
        var route = routeTemplate.Replace(
            "{id:guid}", Guid.NewGuid().ToString(), StringComparison.Ordinal);

        if (method == "PATCH")
            route += "?isActive=true";

        using var request = new HttpRequestMessage(new HttpMethod(method), route);

        if (method is "POST" or "PUT" or "PATCH")
        {
            request.Content = new StringContent(
                "{}",
                System.Text.Encoding.UTF8,
                "application/json");
        }

        return await client.SendAsync(request);
    }

    private static RouteEndpoint[] GetEndpoints(StoreXApiFactory factory) =>
        factory.Services
            .GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .ToArray();

    private static string Normalize(string? route) =>
        (route ?? string.Empty).TrimEnd('/');

    private static async Task<HttpClient> CreateEmployeeClientAsync(
        StoreXApiFactory factory,
        params string[] grantedPermissionCodes)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var dbContext = services.GetRequiredService<StoreXDbContext>();
        var roleManager = services.GetRequiredService<RoleManager<ApplicationRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

        var employeeRole = await roleManager.FindByNameAsync(IdentityRoles.Employee);
        if (employeeRole is null)
        {
            employeeRole = new ApplicationRole(IdentityRoles.Employee);
            var roleResult = await roleManager.CreateAsync(employeeRole);
            if (!roleResult.Succeeded)
                throw new InvalidOperationException("Could not create test Employee role.");
        }

        var branch = new Branch(
            $"CAT-{Guid.NewGuid():N}"[..13],
            "Catalog Authorization Branch",
            "Catalog Authorization Address");
        dbContext.Branches.Add(branch);
        await dbContext.SaveChangesAsync();

        var user = new ApplicationUser
        {
            UserName = $"catalog-employee-{Guid.NewGuid():N}",
            Email = $"catalog-employee-{Guid.NewGuid():N}@storex.test",
            DisplayName = "Catalog Authorization Employee",
            BranchId = branch.Id,
            IsActive = true
        };

        var createResult = await userManager.CreateAsync(user, "StrongPassword123!");
        if (!createResult.Succeeded)
        {
            throw new InvalidOperationException(
                string.Join("; ", createResult.Errors.Select(error => error.Description)));
        }

        var assignRoleResult = await userManager.AddToRoleAsync(user, IdentityRoles.Employee);
        if (!assignRoleResult.Succeeded)
        {
            throw new InvalidOperationException(
                string.Join("; ", assignRoleResult.Errors.Select(error => error.Description)));
        }

        if (grantedPermissionCodes.Length > 0)
        {
            var permissions = await dbContext.Permissions
                .Where(permission => grantedPermissionCodes.Contains(permission.Code))
                .ToListAsync();

            if (permissions.Count != grantedPermissionCodes.Length)
                throw new InvalidOperationException("A requested Catalog permission was not seeded.");

            dbContext.RolePermissions.AddRange(
                permissions.Select(permission => new RolePermission
                {
                    RoleId = employeeRole.Id,
                    PermissionId = permission.Id
                }));
            await dbContext.SaveChangesAsync();
        }

        var authenticationService = services.GetRequiredService<AuthenticationService>();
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
