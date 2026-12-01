using System.Net;
using System.Net.Http.Json;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class PartyEndpointsIntegrationTests
{
    // ---------- Create ----------

    [Theory]
    [InlineData("customers")]
    [InlineData("suppliers")]
    public async Task Create_WithValidRequest_ShouldReturnCreated(string route)
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            Url(route), new { code = " p-001 ", name = "Ahmed Store" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var party = await response.Content.ReadFromJsonAsync<PartyResponse>();

        Assert.NotNull(party);
        Assert.Equal("P-001", party.Code);
        Assert.True(party.IsActive);
        Assert.False(party.IsArchived);
    }

    [Theory]
    [InlineData("customers")]
    [InlineData("suppliers")]
    public async Task Create_WithDuplicateCode_ShouldReturnConflict(string route)
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        await CreateAsync(client, route, "P-001");

        var response = await client.PostAsJsonAsync(
            Url(route), new { code = "p-001", name = "Other" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("customers")]
    [InlineData("suppliers")]
    public async Task Create_WithBlankName_ShouldReturnBadRequest(string route)
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            Url(route), new { code = "P-001", name = "  " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---------- Get ----------

    [Theory]
    [InlineData("customers")]
    [InlineData("suppliers")]
    public async Task GetById_WithUnknownId_ShouldReturnNotFound(string route)
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Url(route)}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("customers")]
    [InlineData("suppliers")]
    public async Task GetById_ShouldReturnTheParty(string route)
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateAsync(client, route, "P-001");

        var response = await client.GetAsync($"{Url(route)}/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var party = await response.Content.ReadFromJsonAsync<PartyResponse>();

        Assert.NotNull(party);
        Assert.Equal(created.Id, party.Id);
    }

    [Fact]
    public async Task GetAll_WithSearch_ShouldFilterAndPage()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        await CreateAsync(client, "customers", "C-001", "Ahmed Store");
        await CreateAsync(client, "customers", "C-002", "Mona Market");

        var response = await client.GetAsync(
            $"{Url("customers")}?search=Mona&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var page = await response.Content
            .ReadFromJsonAsync<PagedResult<PartyResponse>>();

        Assert.NotNull(page);
        Assert.Equal(1, page.TotalCount);
        Assert.Equal("C-002", Assert.Single(page.Items).Code);
    }

    [Fact]
    public async Task GetById_WithIdOfTheOtherPartyType_ShouldReturnNotFound()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var customer = await CreateAsync(client, "customers", "C-001");

        var response = await client.GetAsync(
            $"{Url("suppliers")}/{customer.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---------- Update / status ----------

    [Fact]
    public async Task Update_ShouldReturnOkWithNewValues()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateAsync(client, "customers", "C-001");

        var response = await client.PutAsJsonAsync(
            $"{Url("customers")}/{created.Id}",
            new { name = "New Name", phone = "0111", creditLimit = 300 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var party = await response.Content.ReadFromJsonAsync<PartyResponse>();

        Assert.NotNull(party);
        Assert.Equal("New Name", party.Name);
        Assert.Equal("0111", party.Phone);
        Assert.Equal(300m, party.CreditLimit);
        Assert.Equal("C-001", party.Code);
    }

    [Fact]
    public async Task ChangeStatus_ShouldDeactivateTheParty()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateAsync(client, "suppliers", "S-001");

        var response = await client.PatchAsync(
            $"{Url("suppliers")}/{created.Id}/status",
            JsonContent.Create(new { isActive = false }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var party = await response.Content.ReadFromJsonAsync<PartyResponse>();

        Assert.NotNull(party);
        Assert.False(party.IsActive);
    }

    // ---------- Archive / restore ----------

    [Fact]
    public async Task Archive_ThenUpdate_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateAsync(client, "customers", "C-001");

        var archive = await client.PostAsync(
            $"{Url("customers")}/{created.Id}/archive", null);

        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);

        var update = await client.PutAsJsonAsync(
            $"{Url("customers")}/{created.Id}",
            new { name = "Changed" });

        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
    }

    [Fact]
    public async Task Archive_ShouldHideFromListUntilRestored()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateAsync(client, "customers", "C-001");

        await client.PostAsync(
            $"{Url("customers")}/{created.Id}/archive", null);

        var hidden = await client.GetFromJsonAsync<PagedResult<PartyResponse>>(
            Url("customers"));

        Assert.NotNull(hidden);
        Assert.Empty(hidden.Items);

        var restore = await client.PostAsync(
            $"{Url("customers")}/{created.Id}/restore", null);

        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);

        var visible = await client.GetFromJsonAsync<PagedResult<PartyResponse>>(
            Url("customers"));

        Assert.NotNull(visible);
        Assert.Single(visible.Items);
    }

    [Fact]
    public async Task Archive_WhenAlreadyArchived_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateAsync(client, "suppliers", "S-001");

        await client.PostAsync(
            $"{Url("suppliers")}/{created.Id}/archive", null);

        var again = await client.PostAsync(
            $"{Url("suppliers")}/{created.Id}/archive", null);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Restore_WhenNotArchived_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateAsync(client, "customers", "C-001");

        var response = await client.PostAsync(
            $"{Url("customers")}/{created.Id}/restore", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // ---------- Helpers ----------

    private static string Url(string route) => $"/api/parties/{route}";

    private static async Task<PartyResponse> CreateAsync(
        HttpClient client,
        string route,
        string code,
        string name = "Ahmed Store")
    {
        var response = await client.PostAsJsonAsync(
            Url(route), new { code, name });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var party = await response.Content.ReadFromJsonAsync<PartyResponse>();

        Assert.NotNull(party);

        return party;
    }
}
