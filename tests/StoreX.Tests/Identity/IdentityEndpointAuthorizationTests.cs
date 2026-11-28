using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace StoreX.Tests.Identity;

public sealed class IdentityEndpointAuthorizationTests
{
    [Fact]
    public void EveryUserManagementEndpoint_ShouldRequireItsOwnPermissionPolicy()
    {
        using var factory = new StoreXApiFactory();

        var endpoints = factory.Services
            .GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith(
                "/api/identity/users",
                StringComparison.Ordinal) == true)
            .ToArray();

        Assert.NotEmpty(endpoints);

        foreach (var endpoint in endpoints)
        {
            var authorization = endpoint.Metadata
                .GetOrderedMetadata<IAuthorizeData>();

            Assert.Contains(
                authorization,
                metadata => !string.IsNullOrWhiteSpace(metadata.Policy));
        }

        var getUserById = Assert.Single(
            endpoints,
            endpoint => endpoint.RoutePattern.RawText == "/api/identity/users/{userId:guid}" &&
                        endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?
                            .HttpMethods.Contains("GET") == true);

        Assert.Contains(
            getUserById.Metadata.GetOrderedMetadata<IAuthorizeData>(),
            metadata => metadata.Policy == "Permission:Users.Read");
    }
}
