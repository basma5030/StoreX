using System.Net;
using System.Net.Http.Json;

namespace StoreX.Tests.Catalog;

public sealed class CatalogEndpointIntegrationTests
{
    [Fact]
    public async Task CreateEndpoints_ShouldReturnCreatedResourcesAndLocations()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);

        var categoryResponse = await client.PostAsJsonAsync(
            "/api/categories",
            new { Code = "ENDPOINT-CAT", Name = "Endpoint Category" });

        Assert.Equal(HttpStatusCode.Created, categoryResponse.StatusCode);
        var categoryId = GetIdFromLocation(categoryResponse.Headers.Location);

        var unitResponse = await client.PostAsJsonAsync(
            "/api/units",
            new { Code = "ENDPOINT-UNIT", Name = "Endpoint Unit" });

        Assert.Equal(HttpStatusCode.Created, unitResponse.StatusCode);
        var unitId = GetIdFromLocation(unitResponse.Headers.Location);

        var itemResponse = await client.PostAsJsonAsync(
            "/api/items",
            new
            {
                Code = "ENDPOINT-ITEM",
                Name = "Endpoint Item",
                CategoryId = categoryId,
                UnitId = unitId
            });

        Assert.Equal(HttpStatusCode.Created, itemResponse.StatusCode);
        var itemId = GetIdFromLocation(itemResponse.Headers.Location);

        var proposalResponse = await client.PostAsJsonAsync(
            "/api/price-proposals",
            new
            {
                Lines = new[]
                {
                    new { ItemId = itemId, ProposedAmount = 35m }
                }
            });

        Assert.Equal(HttpStatusCode.Created, proposalResponse.StatusCode);
        Assert.NotNull(proposalResponse.Headers.Location);
        Assert.StartsWith("/api/price-proposals/", proposalResponse.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task GetAllEndpoints_ShouldReturnOkForEveryCatalogResource()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);

        foreach (var route in new[]
        {
            "/api/categories",
            "/api/units",
            "/api/items",
            "/api/price-proposals"
        })
        {
            using var response = await client.GetAsync(route);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task ResourceEndpoints_ShouldReturnNotFoundForUnknownIds()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var id = Guid.NewGuid();
        var requests = new (string Method, string Route, object? Body)[]
        {
            ("GET", $"/api/categories/{id}", null),
            ("GET", $"/api/units/{id}", null),
            ("GET", $"/api/items/{id}", null),
            ("PUT", $"/api/categories/{id}", new { Name = "Updated" }),
            ("PUT", $"/api/units/{id}", new { Name = "Updated" }),
            ("PUT", $"/api/items/{id}", new
            {
                Name = "Updated",
                CategoryId = Guid.NewGuid(),
                UnitId = Guid.NewGuid()
            }),
            ("PATCH", $"/api/items/{id}/status?isActive=false", null),
            ("DELETE", $"/api/categories/{id}", null),
            ("DELETE", $"/api/units/{id}", null),
            ("DELETE", $"/api/items/{id}", null),
            ("POST", $"/api/price-proposals/{id}/approve", null),
            ("POST", $"/api/price-proposals/{id}/reject", null)
        };

        foreach (var (method, route, body) in requests)
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), route);
            if (body is not null)
                request.Content = JsonContent.Create(body);

            using var response = await client.SendAsync(request);
            Assert.True(
                response.StatusCode == HttpStatusCode.NotFound,
                $"{method} {route} returned {(int)response.StatusCode} instead of 404.");
        }
    }

    private static Guid GetIdFromLocation(Uri? location)
    {
        Assert.NotNull(location);
        var lastSegment = location!.OriginalString.TrimEnd('/').Split('/').Last();
        return Guid.Parse(lastSegment);
    }
}
