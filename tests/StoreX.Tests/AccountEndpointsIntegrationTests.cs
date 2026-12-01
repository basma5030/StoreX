using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;

namespace StoreX.Tests;

public class AccountEndpointsIntegrationTests
{
    [Fact]
    public void AccountService_ShouldBeRegisteredForAllItsInterfaces()
    {
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();

        var service =
            scope.ServiceProvider.GetRequiredService<IAccountService>();

        var lookup =
            scope.ServiceProvider.GetRequiredService<IAccountLookup>();

        Assert.Same(service, lookup);
    }

    [Fact]
    public async Task CreateAccount_ShouldReturnCreatedAndNormalizedCode()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/accounts",
            new
            {
                Code = " cash-01 ",
                Name = "Main Cash",
                Type = "Asset",
                IsPostable = true,
                ParentId = (Guid?)null,
                SystemKey = SystemAccountKeys.Cash
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var account = await response.Content.ReadFromJsonAsync<AccountResponse>();

        Assert.NotNull(account);
        Assert.Equal("CASH-01", account.Code);
        Assert.Equal("Main Cash", account.Name);
        Assert.Equal("Asset", account.Type);
        Assert.Equal(SystemAccountKeys.Cash, account.SystemKey);
        Assert.True(account.IsActive);
    }

    [Fact]
    public async Task CreateAccount_WithDuplicateCode_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        await CreateAccountAsync(client, "A1");

        var response = await PostAccountAsync(client, "a1");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task CreateAccount_WithInvalidType_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await PostAccountAsync(client, "A1", type: "Banana");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateAccount_WithUnknownSystemKey_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await PostAccountAsync(
            client, "A1", systemKey: "NotAKey");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateAccount_WithDuplicateSystemKey_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        await CreateAccountAsync(
            client, "A1", systemKey: SystemAccountKeys.Bank);

        var response = await PostAccountAsync(
            client, "A2", systemKey: SystemAccountKeys.Bank);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task CreateAccount_UnderGroupOfSameType_ShouldReturnCreated()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var group = await CreateAccountAsync(
            client, "1000", isPostable: false);

        var child = await CreateAccountAsync(
            client, "1100", parentId: group.Id);

        Assert.Equal(group.Id, child.ParentId);
    }

    [Fact]
    public async Task CreateAccount_UnderPostableParent_ShouldReturnBadRequestWithCode()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var postable = await CreateAccountAsync(
            client, "1000", isPostable: true);

        var response = await PostAccountAsync(
            client, "1100", parentId: postable.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();

        Assert.Contains("Accounting.Account.InvalidParent", content);
    }

    [Fact]
    public async Task GetAllAccounts_ShouldReturnCreatedAccounts()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        await CreateAccountAsync(client, "A1");
        await CreateAccountAsync(client, "A2");

        var response = await client.GetAsync(
            "/api/accounts?pageNumber=1&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();

        Assert.Contains("A1", content);
        Assert.Contains("A2", content);
    }

    [Fact]
    public async Task GetAccountById_WhenAccountExists_ShouldReturnOk()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateAccountAsync(client, "A1");

        var response = await client.GetAsync($"/api/accounts/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var account = await response.Content.ReadFromJsonAsync<AccountResponse>();

        Assert.NotNull(account);
        Assert.Equal(created.Id, account.Id);
    }

    [Fact]
    public async Task GetAccountById_WhenAccountDoesNotExist_ShouldReturnNotFound()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/accounts/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UpdateAccount_ShouldUpdateNameAndPostableFlag()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateAccountAsync(client, "A1", name: "Old Name");

        var response = await client.PutAsJsonAsync(
            $"/api/accounts/{created.Id}",
            new { Name = "New Name", IsPostable = false });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var account = await response.Content.ReadFromJsonAsync<AccountResponse>();

        Assert.NotNull(account);
        Assert.Equal("New Name", account.Name);
        Assert.False(account.IsPostable);
        Assert.Equal("A1", account.Code);
    }

    [Fact]
    public async Task UpdateAccount_WhenAccountDoesNotExist_ShouldReturnNotFound()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync(
            $"/api/accounts/{Guid.NewGuid()}",
            new { Name = "Name", IsPostable = true });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ChangeAccountStatus_ShouldUpdateActiveStatus()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateAccountAsync(client, "A1");

        var response = await client.PatchAsJsonAsync(
            $"/api/accounts/{created.Id}/status",
            new { IsActive = false });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var account = await response.Content.ReadFromJsonAsync<AccountResponse>();

        Assert.NotNull(account);
        Assert.False(account.IsActive);
    }

    [Fact]
    public async Task ChangeAccountStatus_DeactivatingSystemAccount_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateAccountAsync(
            client, "A1", systemKey: SystemAccountKeys.Cash);

        var response = await client.PatchAsJsonAsync(
            $"/api/accounts/{created.Id}/status",
            new { IsActive = false });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DeleteAccount_ShouldNotBeSupported()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateAccountAsync(client, "A1");

        var response = await client.DeleteAsync($"/api/accounts/{created.Id}");

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    private static Task<HttpResponseMessage> PostAccountAsync(
        HttpClient client,
        string code,
        string name = "Test Account",
        string type = "Asset",
        bool isPostable = true,
        Guid? parentId = null,
        string? systemKey = null)
    {
        return client.PostAsJsonAsync(
            "/api/accounts",
            new
            {
                Code = code,
                Name = name,
                Type = type,
                IsPostable = isPostable,
                ParentId = parentId,
                SystemKey = systemKey
            });
    }

    private static async Task<AccountResponse> CreateAccountAsync(
        HttpClient client,
        string code,
        string name = "Test Account",
        string type = "Asset",
        bool isPostable = true,
        Guid? parentId = null,
        string? systemKey = null)
    {
        var response = await PostAccountAsync(
            client, code, name, type, isPostable, parentId, systemKey);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var account = await response.Content.ReadFromJsonAsync<AccountResponse>();

        Assert.NotNull(account);

        return account;
    }
}
