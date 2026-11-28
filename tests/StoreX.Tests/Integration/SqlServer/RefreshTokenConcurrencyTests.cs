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
}
