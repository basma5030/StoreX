using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;

namespace StoreX.Tests;

public class AccountingPeriodEndpointsIntegrationTests
{
    private const string BaseUrl = "/api/accounting-periods";

    [Fact]
    public void AccountingPeriodService_ShouldBeRegisteredForAllItsInterfaces()
    {
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();

        var service =
            scope.ServiceProvider.GetRequiredService<IAccountingPeriodService>();

        var lookup =
            scope.ServiceProvider.GetRequiredService<IAccountingPeriodLookup>();

        Assert.Same(service, lookup);
    }

    [Fact]
    public async Task CreatePeriod_ShouldReturnCreatedWithLocation()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await PostPeriodAsync(
            client, "January 2026", "2026-01-01", "2026-01-31");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var period =
            await response.Content.ReadFromJsonAsync<AccountingPeriodResponse>();

        Assert.NotNull(period);
        Assert.Equal("January 2026", period.Name);
        Assert.Equal("Open", period.Status);
        Assert.Equal(new DateOnly(2026, 1, 1), period.StartDate);
    }

    [Fact]
    public async Task CreatePeriod_WhenOverlapping_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        await CreatePeriodAsync(client, "January", "2026-01-01", "2026-01-31");

        var response = await PostPeriodAsync(
            client, "Overlap", "2026-01-15", "2026-02-15");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task CreatePeriod_WithStartAfterEnd_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await PostPeriodAsync(
            client, "Bad", "2026-02-01", "2026-01-01");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetPeriod_WithUnknownId_ShouldReturnNotFound()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{BaseUrl}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetAllPeriods_ShouldReturnPagedList()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        await CreatePeriodAsync(client, "January", "2026-01-01", "2026-01-31");

        var response = await client.GetAsync(BaseUrl);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(1, body.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task UpdatePeriod_ShouldReturnOk()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreatePeriodAsync(
            client, "January", "2026-01-01", "2026-01-31");

        var response = await PutPeriodAsync(
            client, created.Id, "Jan renamed", "2026-01-01", "2026-01-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var updated =
            await response.Content.ReadFromJsonAsync<AccountingPeriodResponse>();

        Assert.Equal("Jan renamed", updated!.Name);
    }

    [Fact]
    public async Task UpdatePeriod_WithUnknownId_ShouldReturnNotFound()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await PutPeriodAsync(
            client, Guid.NewGuid(), "X", "2026-01-01", "2026-01-31");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ClosePeriod_ShouldReturnClosedPeriod()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreatePeriodAsync(
            client, "January", "2026-01-01", "2026-01-31");

        var response = await client.PostAsync(
            $"{BaseUrl}/{created.Id}/close", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var closed =
            await response.Content.ReadFromJsonAsync<AccountingPeriodResponse>();

        Assert.Equal("Closed", closed!.Status);
        Assert.NotNull(closed.ClosedAtUtc);
    }

    [Fact]
    public async Task ClosePeriod_Twice_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreatePeriodAsync(
            client, "January", "2026-01-01", "2026-01-31");

        await client.PostAsync($"{BaseUrl}/{created.Id}/close", null);

        var response = await client.PostAsync(
            $"{BaseUrl}/{created.Id}/close", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task UpdatePeriod_WhenClosed_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreatePeriodAsync(
            client, "January", "2026-01-01", "2026-01-31");

        await client.PostAsync($"{BaseUrl}/{created.Id}/close", null);

        var response = await PutPeriodAsync(
            client, created.Id, "Changed", "2026-01-01", "2026-01-31");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task ReopenPeriod_ShouldReturnOpenPeriod()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreatePeriodAsync(
            client, "January", "2026-01-01", "2026-01-31");

        await client.PostAsync($"{BaseUrl}/{created.Id}/close", null);

        var response = await client.PostAsync(
            $"{BaseUrl}/{created.Id}/reopen", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var reopened =
            await response.Content.ReadFromJsonAsync<AccountingPeriodResponse>();

        Assert.Equal("Open", reopened!.Status);
        Assert.Null(reopened.ClosedAtUtc);
    }

    [Fact]
    public async Task ReopenPeriod_WhenAlreadyOpen_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreatePeriodAsync(
            client, "January", "2026-01-01", "2026-01-31");

        var response = await client.PostAsync(
            $"{BaseUrl}/{created.Id}/reopen", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task DeletePeriod_ShouldNotBeAllowed()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreatePeriodAsync(
            client, "January", "2026-01-01", "2026-01-31");

        var response = await client.DeleteAsync($"{BaseUrl}/{created.Id}");

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    // ---------- Helpers ----------

    private static Task<HttpResponseMessage> PostPeriodAsync(
        HttpClient client,
        string name,
        string start,
        string end)
    {
        return client.PostAsJsonAsync(
            BaseUrl,
            new
            {
                Name = name,
                StartDate = start,
                EndDate = end
            });
    }

    private static Task<HttpResponseMessage> PutPeriodAsync(
        HttpClient client,
        Guid id,
        string name,
        string start,
        string end)
    {
        return client.PutAsJsonAsync(
            $"{BaseUrl}/{id}",
            new
            {
                Name = name,
                StartDate = start,
                EndDate = end
            });
    }

    private static async Task<AccountingPeriodResponse> CreatePeriodAsync(
        HttpClient client,
        string name,
        string start,
        string end)
    {
        var response = await PostPeriodAsync(client, name, start, end);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var period =
            await response.Content.ReadFromJsonAsync<AccountingPeriodResponse>();

        Assert.NotNull(period);

        return period;
    }
}
