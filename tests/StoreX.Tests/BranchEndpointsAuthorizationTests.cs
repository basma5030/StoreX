using System.Net;
using StoreX.Api.Modules.Organization.Domain;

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
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(
            factory,
            [OrganizationPermissions.BranchesRead]);

        var response = await client.GetAsync("/api/branches");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
