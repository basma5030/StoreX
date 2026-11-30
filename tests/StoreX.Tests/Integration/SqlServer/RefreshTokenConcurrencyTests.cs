using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using StoreX.Api.Modules.Identity.Application;
using StoreX.Tests.Infrastructure.SqlServer;

namespace StoreX.Tests.Integration.SqlServer;

[Collection(SqlServerTestCollection.Name)]
public sealed class RefreshTokenConcurrencyTests
{
    private readonly SqlServerTestFixture _fixture;

    public RefreshTokenConcurrencyTests(SqlServerTestFixture fixture)
    {
        _fixture = fixture;
    }

    [SqlServerFact]
    public async Task ConcurrentRefreshOfSameToken_ShouldRotateOnceAndRevokeReplacementOnReuse()
    {
        using var factory = new StoreXApiFactory(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:StoreX"] = _fixture.ConnectionString
            },
            useSqlServer: true);

        var authenticated = await StoreXTestClient
            .CreateAuthenticatedClientWithTokensAsync(factory);
        using var client = authenticated.Client;

        var request = new RefreshTokenRequest(authenticated.RefreshToken);

        var responses = await Task.WhenAll(
            client.PostAsJsonAsync("/api/identity/refresh", request),
            client.PostAsJsonAsync("/api/identity/refresh", request));

        Assert.Single(responses, response =>
            response.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, response =>
            response.StatusCode == HttpStatusCode.Unauthorized);

        var successfulResponse = Assert.Single(
            responses,
            response => response.StatusCode == HttpStatusCode.OK);

        var rotated = await successfulResponse.Content
            .ReadFromJsonAsync<RefreshTokenResponse>();

        Assert.NotNull(rotated);
        Assert.False(string.IsNullOrWhiteSpace(rotated.RefreshToken));

        // Reuse detection revokes the replacement token created by the winning request.
        var replacementReuse = await client.PostAsJsonAsync(
            "/api/identity/refresh",
            new RefreshTokenRequest(rotated.RefreshToken));

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            replacementReuse.StatusCode);
    }

    [SqlServerFact]
    public async Task ConcurrentDeactivationOfTwoAdmins_ShouldNeverRemoveTheLastActiveAdmin()
    {
        using var factory = new StoreXApiFactory(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:StoreX"] = _fixture.ConnectionString
            },
            useSqlServer: true);

        // Isolate the invariant from users left by earlier SQL integration tests.
        await using (var resetScope = factory.Services.CreateAsyncScope())
        {
            var dbContext = resetScope.ServiceProvider
                .GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();

            await dbContext.Users
                .IgnoreQueryFilters()
                .ExecuteUpdateAsync(update => update.SetProperty(
                    user => user.IsActive,
                    false));
        }

        var firstAdmin = await StoreXTestClient
            .CreateAuthenticatedClientWithTokensAsync(factory);
        var secondAdmin = await StoreXTestClient
            .CreateAuthenticatedClientWithTokensAsync(factory);

        using var firstClient = firstAdmin.Client;
        using var secondClient = secondAdmin.Client;

        var responses = await Task.WhenAll(
            firstClient.PutAsync(
                $"/api/identity/users/{secondAdmin.UserId}/deactivate",
                content: null),
            secondClient.PutAsync(
                $"/api/identity/users/{firstAdmin.UserId}/deactivate",
                content: null));

        Assert.Single(
            responses,
            response => response.StatusCode == HttpStatusCode.NoContent);

        Assert.Single(
            responses,
            response => response.StatusCode is
                HttpStatusCode.BadRequest or HttpStatusCode.Forbidden);

        await using var verificationScope = factory.Services.CreateAsyncScope();
        var userManager = verificationScope.ServiceProvider
            .GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<
                StoreX.Api.Modules.Identity.Domain.ApplicationUser>>();

        var admins = await userManager.GetUsersInRoleAsync(
            StoreX.Api.Modules.Identity.Domain.IdentityRoles.Admin);

        Assert.Equal(1, admins.Count(user => user.IsActive));
    }

    [SqlServerFact]
    public async Task ConcurrentArchiveAndAdminRoleRemoval_ShouldNeverRemoveLastActiveAdmin()
    {
        using var factory = new StoreXApiFactory(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:StoreX"] = _fixture.ConnectionString
            },
            useSqlServer: true);

        await using (var resetScope = factory.Services.CreateAsyncScope())
        {
            var dbContext = resetScope.ServiceProvider
                .GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();

            await dbContext.Users
                .IgnoreQueryFilters()
                .ExecuteUpdateAsync(update => update.SetProperty(
                    user => user.IsActive,
                    false));
        }

        var firstAdmin = await StoreXTestClient
            .CreateAuthenticatedClientWithTokensAsync(factory);
        var secondAdmin = await StoreXTestClient
            .CreateAuthenticatedClientWithTokensAsync(factory);

        using var firstClient = firstAdmin.Client;
        using var secondClient = secondAdmin.Client;

        var responses = await Task.WhenAll(
            firstClient.DeleteAsync($"/api/identity/users/{secondAdmin.UserId}"),
            secondClient.DeleteAsync(
                $"/api/identity/users/{firstAdmin.UserId}/roles/Admin"));

        Assert.Single(
            responses,
            response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(
            responses,
            response => response.StatusCode is
                HttpStatusCode.BadRequest or HttpStatusCode.Forbidden);

        await using var verificationScope = factory.Services.CreateAsyncScope();
        var userManager = verificationScope.ServiceProvider
            .GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<
                StoreX.Api.Modules.Identity.Domain.ApplicationUser>>();

        var admins = await userManager.GetUsersInRoleAsync(
            StoreX.Api.Modules.Identity.Domain.IdentityRoles.Admin);

        Assert.Equal(1, admins.Count(user => user.IsActive));
    }

}
