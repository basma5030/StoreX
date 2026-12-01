using System.Net;
using System.Net.Http.Json;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class TreasuryAccountsEndpointsIntegrationTests
{
    private const string CashboxesUrl = "/api/treasury/cashboxes";
    private const string BankAccountsUrl = "/api/treasury/bank-accounts";

    private static int _counter = 1000;

    // ---------- Cashboxes ----------

    [Fact]
    public async Task Cashbox_Create_ShouldReturnCreated()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var branchId = await CreateBranchAsync(client);
        var accountId = await CreateAccountAsync(client);

        var response = await client.PostAsJsonAsync(CashboxesUrl, new
        {
            code = " cb-001 ",
            name = "Main Cashbox",
            branchId,
            accountId
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var cashbox = await response.Content.ReadFromJsonAsync<CashboxResponse>();

        Assert.NotNull(cashbox);
        Assert.Equal("CB-001", cashbox.Code);
        Assert.Equal(branchId, cashbox.BranchId);
        Assert.Equal(accountId, cashbox.AccountId);
        Assert.True(cashbox.IsActive);
    }

    [Fact]
    public async Task Cashbox_Create_WithBlankName_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var branchId = await CreateBranchAsync(client);
        var accountId = await CreateAccountAsync(client);

        var response = await client.PostAsJsonAsync(CashboxesUrl, new
        {
            code = "CB-001",
            name = "  ",
            branchId,
            accountId
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Cashbox_Create_WithUnknownBranch_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var accountId = await CreateAccountAsync(client);

        var response = await client.PostAsJsonAsync(CashboxesUrl, new
        {
            code = "CB-001",
            name = "Main",
            branchId = Guid.NewGuid(),
            accountId
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Cashbox_Create_WithDuplicateCode_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        await CreateCashboxAsync(client, "CB-001");

        var response = await client.PostAsJsonAsync(CashboxesUrl, new
        {
            code = "cb-001",
            name = "Other",
            branchId = await CreateBranchAsync(client),
            accountId = await CreateAccountAsync(client)
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Cashbox_Create_WhenBranchAlreadyHasOne_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var first = await CreateCashboxAsync(client, "CB-001");

        var response = await client.PostAsJsonAsync(CashboxesUrl, new
        {
            code = "CB-002",
            name = "Second",
            branchId = first.BranchId,
            accountId = await CreateAccountAsync(client)
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Cashbox_GetById_WithUnknownId_ShouldReturnNotFound()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{CashboxesUrl}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Cashbox_GetById_ShouldReturnTheCashbox()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateCashboxAsync(client, "CB-001");

        var response = await client.GetAsync($"{CashboxesUrl}/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var cashbox = await response.Content.ReadFromJsonAsync<CashboxResponse>();

        Assert.NotNull(cashbox);
        Assert.Equal(created.Id, cashbox.Id);
    }

    [Fact]
    public async Task Cashbox_GetAll_WithSearch_ShouldFilter()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        await CreateCashboxAsync(client, "CB-001", "Main Cashbox");
        await CreateCashboxAsync(client, "CB-002", "Cairo Cashbox");

        var page = await client.GetFromJsonAsync<PagedResult<CashboxResponse>>(
            $"{CashboxesUrl}?search=Cairo");

        Assert.NotNull(page);
        Assert.Equal("CB-002", Assert.Single(page.Items).Code);
    }

    [Fact]
    public async Task Cashbox_Update_ShouldChangeTheName()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateCashboxAsync(client, "CB-001");

        var response = await client.PutAsJsonAsync(
            $"{CashboxesUrl}/{created.Id}", new { name = "New Name" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var cashbox = await response.Content.ReadFromJsonAsync<CashboxResponse>();

        Assert.NotNull(cashbox);
        Assert.Equal("New Name", cashbox.Name);
        Assert.Equal("CB-001", cashbox.Code);
    }

    [Fact]
    public async Task Cashbox_ChangeStatus_ShouldDeactivateTheCashbox()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateCashboxAsync(client, "CB-001");

        var response = await client.PatchAsync(
            $"{CashboxesUrl}/{created.Id}/status",
            JsonContent.Create(new { isActive = false }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var cashbox = await response.Content.ReadFromJsonAsync<CashboxResponse>();

        Assert.NotNull(cashbox);
        Assert.False(cashbox.IsActive);
    }

    // ---------- Bank accounts ----------

    [Fact]
    public async Task BankAccount_Create_ShouldReturnCreated()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var accountId = await CreateAccountAsync(client);

        var response = await client.PostAsJsonAsync(BankAccountsUrl, new
        {
            code = " ba-001 ",
            name = "Main Account",
            bankName = "National Bank",
            accountNumber = "123456",
            accountId
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var bankAccount = await response.Content
            .ReadFromJsonAsync<BankAccountResponse>();

        Assert.NotNull(bankAccount);
        Assert.Equal("BA-001", bankAccount.Code);
        Assert.Equal("National Bank", bankAccount.BankName);
        Assert.Equal(accountId, bankAccount.AccountId);
        Assert.True(bankAccount.IsActive);
    }

    [Fact]
    public async Task BankAccount_Create_WithUnknownAccount_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(BankAccountsUrl, new
        {
            code = "BA-001",
            name = "Main",
            bankName = "Bank",
            accountNumber = "123",
            accountId = Guid.NewGuid()
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task BankAccount_Create_WithDuplicateCode_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        await CreateBankAccountAsync(client, "BA-001");

        var response = await client.PostAsJsonAsync(BankAccountsUrl, new
        {
            code = "ba-001",
            name = "Other",
            bankName = "Bank",
            accountNumber = "999",
            accountId = await CreateAccountAsync(client)
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task BankAccount_Create_WhenAccountIsUsedByACashbox_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var cashbox = await CreateCashboxAsync(client, "CB-001");

        var response = await client.PostAsJsonAsync(BankAccountsUrl, new
        {
            code = "BA-001",
            name = "Main",
            bankName = "Bank",
            accountNumber = "123",
            accountId = cashbox.AccountId
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task BankAccount_GetById_WithUnknownId_ShouldReturnNotFound()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{BankAccountsUrl}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task BankAccount_GetAll_WithSearch_ShouldFilterByBankName()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        await CreateBankAccountAsync(client, "BA-001", "National Bank");
        await CreateBankAccountAsync(client, "BA-002", "Delta Bank");

        var page = await client.GetFromJsonAsync<PagedResult<BankAccountResponse>>(
            $"{BankAccountsUrl}?search=Delta");

        Assert.NotNull(page);
        Assert.Equal("BA-002", Assert.Single(page.Items).Code);
    }

    [Fact]
    public async Task BankAccount_Update_ShouldChangeTheDetails()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateBankAccountAsync(client, "BA-001");

        var response = await client.PutAsJsonAsync(
            $"{BankAccountsUrl}/{created.Id}",
            new { name = "New Name", bankName = "New Bank", accountNumber = "999" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var bankAccount = await response.Content
            .ReadFromJsonAsync<BankAccountResponse>();

        Assert.NotNull(bankAccount);
        Assert.Equal("New Name", bankAccount.Name);
        Assert.Equal("New Bank", bankAccount.BankName);
        Assert.Equal("999", bankAccount.AccountNumber);
    }

    [Fact]
    public async Task BankAccount_ChangeStatus_ShouldDeactivateTheBankAccount()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var created = await CreateBankAccountAsync(client, "BA-001");

        var response = await client.PatchAsync(
            $"{BankAccountsUrl}/{created.Id}/status",
            JsonContent.Create(new { isActive = false }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var bankAccount = await response.Content
            .ReadFromJsonAsync<BankAccountResponse>();

        Assert.NotNull(bankAccount);
        Assert.False(bankAccount.IsActive);
    }

    // ---------- Helpers ----------

    private static async Task<Guid> CreateBranchAsync(HttpClient client)
    {
        var number = Interlocked.Increment(ref _counter);

        var response = await client.PostAsJsonAsync("/api/branches", new
        {
            code = $"BR-{number}",
            name = $"Branch {number}",
            address = "Cairo"
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var branch = await response.Content.ReadFromJsonAsync<BranchResponse>();

        Assert.NotNull(branch);

        return branch.Id;
    }

    private static async Task<Guid> CreateAccountAsync(HttpClient client)
    {
        var number = Interlocked.Increment(ref _counter);

        var response = await client.PostAsJsonAsync("/api/accounts", new
        {
            code = $"1{number}",
            name = $"Account {number}",
            type = "Asset",
            isPostable = true
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var account = await response.Content.ReadFromJsonAsync<AccountResponse>();

        Assert.NotNull(account);

        return account.Id;
    }

    private static async Task<CashboxResponse> CreateCashboxAsync(
        HttpClient client,
        string code,
        string name = "Main Cashbox")
    {
        var response = await client.PostAsJsonAsync(CashboxesUrl, new
        {
            code,
            name,
            branchId = await CreateBranchAsync(client),
            accountId = await CreateAccountAsync(client)
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var cashbox = await response.Content.ReadFromJsonAsync<CashboxResponse>();

        Assert.NotNull(cashbox);

        return cashbox;
    }

    private static async Task<BankAccountResponse> CreateBankAccountAsync(
        HttpClient client,
        string code,
        string bankName = "National Bank")
    {
        var response = await client.PostAsJsonAsync(BankAccountsUrl, new
        {
            code,
            name = "Main Account",
            bankName,
            accountNumber = "123456",
            accountId = await CreateAccountAsync(client)
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var bankAccount = await response.Content
            .ReadFromJsonAsync<BankAccountResponse>();

        Assert.NotNull(bankAccount);

        return bankAccount;
    }
}
