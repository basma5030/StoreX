using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class ReceiptEndpointsIntegrationTests
{
    private const string ReceiptsUrl = "/api/treasury/receipts";
    private const int CashboxType = 1;

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private static int _counter = 3000;

    // ---------- Create ----------

    [Fact]
    public async Task Create_ShouldReturnCreatedDraft()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsJsonAsync(
            ReceiptsUrl, NewBody(setup, 250m));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var receipt = await response.Content.ReadFromJsonAsync<ReceiptResponse>();

        Assert.NotNull(receipt);
        Assert.Equal("RCT-000001", receipt.Number);
        Assert.Equal(DocumentStatus.Draft, receipt.Status);
        Assert.Equal(250m, receipt.Amount);
        Assert.Equal(setup.CustomerId, receipt.CustomerId);
        Assert.Equal(setup.CashboxId, receipt.TreasuryAccountId);
    }

    [Fact]
    public async Task Create_WithZeroAmount_ShouldReturnBadRequest()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsJsonAsync(
            ReceiptsUrl, NewBody(setup, 0m));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithUnknownCustomer_ShouldReturnBadRequest()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsJsonAsync(ReceiptsUrl, new
        {
            branchId = setup.BranchId,
            date = Today,
            treasuryAccountType = CashboxType,
            treasuryAccountId = setup.CashboxId,
            customerId = Guid.NewGuid(),
            amount = 100m
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(TreasuryErrors.PartyNotFoundCode, await CodeAsync(response));
    }

    [Fact]
    public async Task Create_WithCashboxOfAnotherBranch_ShouldReturnBadRequest()
    {
        using var setup = await NewSetupAsync();
        var otherBranchId = await CreateBranchAsync(setup.Client);

        var response = await setup.Client.PostAsJsonAsync(ReceiptsUrl, new
        {
            branchId = otherBranchId,
            date = Today,
            treasuryAccountType = CashboxType,
            treasuryAccountId = setup.CashboxId,
            customerId = setup.CustomerId,
            amount = 100m
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(TreasuryErrors.CashboxBranchMismatchCode, await CodeAsync(response));
    }

    // ---------- Get / List ----------

    [Fact]
    public async Task GetById_WithUnknownId_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.GetAsync($"{ReceiptsUrl}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetById_ShouldReturnTheReceipt()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateReceiptAsync(setup);

        var response = await setup.Client.GetAsync($"{ReceiptsUrl}/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var receipt = await response.Content.ReadFromJsonAsync<ReceiptResponse>();

        Assert.NotNull(receipt);
        Assert.Equal(created.Id, receipt.Id);
        Assert.Equal(created.Number, receipt.Number);
    }

    [Fact]
    public async Task GetAll_ShouldPageAndFilterByStatus()
    {
        using var setup = await NewSetupAsync();
        var first = await CreateReceiptAsync(setup);
        await CreateReceiptAsync(setup);
        await setup.Client.PostAsync($"{ReceiptsUrl}/{first.Id}/confirm", null);

        var all = await setup.Client.GetFromJsonAsync<PagedResult<ReceiptResponse>>(
            $"{ReceiptsUrl}?pageNumber=1&pageSize=1");
        var confirmed = await setup.Client.GetFromJsonAsync<PagedResult<ReceiptResponse>>(
            $"{ReceiptsUrl}?status=2");

        Assert.NotNull(all);
        Assert.Equal(2, all.TotalCount);
        Assert.Single(all.Items);

        Assert.NotNull(confirmed);
        Assert.Equal(first.Id, Assert.Single(confirmed.Items).Id);
    }

    // ---------- Update / Delete ----------

    [Fact]
    public async Task Update_ShouldChangeTheDraft()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateReceiptAsync(setup);

        var response = await setup.Client.PutAsJsonAsync(
            $"{ReceiptsUrl}/{created.Id}", NewUpdateBody(setup, 55.5m, "Changed"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var updated = await response.Content.ReadFromJsonAsync<ReceiptResponse>();

        Assert.NotNull(updated);
        Assert.Equal(created.Number, updated.Number);
        Assert.Equal(55.5m, updated.Amount);
        Assert.Equal("Changed", updated.Description);
    }

    [Fact]
    public async Task Update_WithUnknownId_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PutAsJsonAsync(
            $"{ReceiptsUrl}/{Guid.NewGuid()}", NewUpdateBody(setup, 10m, null));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Update_WhenConfirmed_ShouldReturnConflict()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateReceiptAsync(setup);
        await setup.Client.PostAsync($"{ReceiptsUrl}/{created.Id}/confirm", null);

        var response = await setup.Client.PutAsJsonAsync(
            $"{ReceiptsUrl}/{created.Id}", NewUpdateBody(setup, 10m, null));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(TreasuryErrors.DocumentNotDraftCode, await CodeAsync(response));
    }

    [Fact]
    public async Task Delete_ShouldRemoveTheDraft()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateReceiptAsync(setup);

        var response = await setup.Client.DeleteAsync($"{ReceiptsUrl}/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var after = await setup.Client.GetAsync($"{ReceiptsUrl}/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, after.StatusCode);
    }

    [Fact]
    public async Task Delete_WithUnknownId_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.DeleteAsync($"{ReceiptsUrl}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Delete_WhenConfirmed_ShouldReturnConflict()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateReceiptAsync(setup);
        await setup.Client.PostAsync($"{ReceiptsUrl}/{created.Id}/confirm", null);

        var response = await setup.Client.DeleteAsync($"{ReceiptsUrl}/{created.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // ---------- Confirm ----------

    [Fact]
    public async Task Confirm_ShouldReturnConfirmedReceiptWithJournalEntry()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateReceiptAsync(setup);

        var response = await setup.Client.PostAsync(
            $"{ReceiptsUrl}/{created.Id}/confirm", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var confirmed = await response.Content.ReadFromJsonAsync<ReceiptResponse>();

        Assert.NotNull(confirmed);
        Assert.Equal(DocumentStatus.Confirmed, confirmed.Status);
        Assert.NotNull(confirmed.JournalEntryId);
        Assert.NotNull(confirmed.ConfirmedAtUtc);
    }

    [Fact]
    public async Task Confirm_Twice_ShouldReturnConflict()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateReceiptAsync(setup);
        await setup.Client.PostAsync($"{ReceiptsUrl}/{created.Id}/confirm", null);

        var second = await setup.Client.PostAsync(
            $"{ReceiptsUrl}/{created.Id}/confirm", null);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Confirm_WithUnknownId_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsync(
            $"{ReceiptsUrl}/{Guid.NewGuid()}/confirm", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Confirm_WithoutReceivablesAccount_ShouldReturnBadRequestAndStayDraft()
    {
        using var setup = await NewSetupAsync(withReceivables: false);
        var created = await CreateReceiptAsync(setup);

        var response = await setup.Client.PostAsync(
            $"{ReceiptsUrl}/{created.Id}/confirm", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(TreasuryErrors.SystemAccountMissingCode, await CodeAsync(response));

        var after = await setup.Client.GetFromJsonAsync<ReceiptResponse>(
            $"{ReceiptsUrl}/{created.Id}");

        Assert.NotNull(after);
        Assert.Equal(DocumentStatus.Draft, after.Status);
    }

    // ---------- Reverse ----------

    [Fact]
    public async Task Reverse_ShouldReturnReversedReceipt()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateReceiptAsync(setup);
        await setup.Client.PostAsync($"{ReceiptsUrl}/{created.Id}/confirm", null);

        var response = await setup.Client.PostAsJsonAsync(
            $"{ReceiptsUrl}/{created.Id}/reverse",
            new { reason = "  Entered by mistake  " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var reversed = await response.Content.ReadFromJsonAsync<ReceiptResponse>();

        Assert.NotNull(reversed);
        Assert.Equal(DocumentStatus.Reversed, reversed.Status);
        Assert.NotNull(reversed.ReversalJournalEntryId);
        Assert.Equal("Entered by mistake", reversed.ReversalReason);
    }

    [Fact]
    public async Task Reverse_WhenDraft_ShouldReturnConflict()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateReceiptAsync(setup);

        var response = await setup.Client.PostAsJsonAsync(
            $"{ReceiptsUrl}/{created.Id}/reverse", new { reason = "Reason" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(TreasuryErrors.DocumentNotConfirmedCode, await CodeAsync(response));
    }

    [Fact]
    public async Task Reverse_WithBlankReason_ShouldReturnBadRequest()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateReceiptAsync(setup);
        await setup.Client.PostAsync($"{ReceiptsUrl}/{created.Id}/confirm", null);

        var response = await setup.Client.PostAsJsonAsync(
            $"{ReceiptsUrl}/{created.Id}/reverse", new { reason = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---------- Customer balance ----------

    [Fact]
    public async Task CustomerBalance_ShouldFollowConfirmAndReverse()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateReceiptAsync(setup, 100m);

        var beforeConfirm = await GetBalanceAsync(setup);
        Assert.Equal(0m, beforeConfirm);

        await setup.Client.PostAsync($"{ReceiptsUrl}/{created.Id}/confirm", null);

        // The customer paid 100, so the company owes them 100: balance is -100.
        var afterConfirm = await GetBalanceAsync(setup);
        Assert.Equal(-100m, afterConfirm);

        await setup.Client.PostAsJsonAsync(
            $"{ReceiptsUrl}/{created.Id}/reverse", new { reason = "Mistake" });

        var afterReverse = await GetBalanceAsync(setup);
        Assert.Equal(0m, afterReverse);
    }

    // ---------- Helpers ----------

    private sealed class Setup : IDisposable
    {
        public required StoreXApiFactory Factory { get; init; }
        public required HttpClient Client { get; init; }
        public required Guid BranchId { get; init; }
        public required Guid CashboxId { get; init; }
        public required Guid CustomerId { get; init; }

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }

    private static async Task<Setup> NewSetupAsync(bool withReceivables = true)
    {
        var factory = new StoreXApiFactory();
        var client = factory.CreateClient();

        // An open period that covers today (receipts and reversals use today).
        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();

            context.AccountingPeriods.Add(new AccountingPeriod(
                $"Year {Today.Year}",
                new DateOnly(Today.Year, 1, 1),
                new DateOnly(Today.Year, 12, 31)));

            await context.SaveChangesAsync();
        }

        var branchId = await CreateBranchAsync(client);
        var cashAccountId = await CreateAccountAsync(client, "Cash", null);

        if (withReceivables)
            await CreateAccountAsync(client, "Receivables", "Receivables");

        var cashboxResponse = await client.PostAsJsonAsync("/api/treasury/cashboxes", new
        {
            code = $"CB-{Interlocked.Increment(ref _counter)}",
            name = "Main Cashbox",
            branchId,
            accountId = cashAccountId
        });

        Assert.Equal(HttpStatusCode.Created, cashboxResponse.StatusCode);

        var cashbox = await cashboxResponse.Content.ReadFromJsonAsync<CashboxResponse>();

        Assert.NotNull(cashbox);

        var customerResponse = await client.PostAsJsonAsync("/api/parties/customers", new
        {
            code = $"CUS-{Interlocked.Increment(ref _counter)}",
            name = "Test Customer"
        });

        Assert.Equal(HttpStatusCode.Created, customerResponse.StatusCode);

        var customer = await customerResponse.Content.ReadFromJsonAsync<PartyResponse>();

        Assert.NotNull(customer);

        return new Setup
        {
            Factory = factory,
            Client = client,
            BranchId = branchId,
            CashboxId = cashbox.Id,
            CustomerId = customer.Id
        };
    }

    private static object NewBody(Setup setup, decimal amount)
    {
        return new
        {
            branchId = setup.BranchId,
            date = Today,
            treasuryAccountType = CashboxType,
            treasuryAccountId = setup.CashboxId,
            customerId = setup.CustomerId,
            amount,
            description = "Test"
        };
    }

    private static object NewUpdateBody(Setup setup, decimal amount, string? description)
    {
        return new
        {
            date = Today,
            treasuryAccountType = CashboxType,
            treasuryAccountId = setup.CashboxId,
            customerId = setup.CustomerId,
            amount,
            description
        };
    }

    private static async Task<ReceiptResponse> CreateReceiptAsync(
        Setup setup,
        decimal amount = 100m)
    {
        var response = await setup.Client.PostAsJsonAsync(
            ReceiptsUrl, NewBody(setup, amount));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var receipt = await response.Content.ReadFromJsonAsync<ReceiptResponse>();

        Assert.NotNull(receipt);

        return receipt;
    }

    private static async Task<decimal> GetBalanceAsync(Setup setup)
    {
        var response = await setup.Client.GetAsync(
    $"/api/parties/customers/{setup.CustomerId}/balance" +
    $"?asOfDate={Today:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var balance = await response.Content.ReadFromJsonAsync<PartyBalanceResponse>();

        Assert.NotNull(balance);

        return balance.Balance;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        return json.GetProperty("code").GetString();
    }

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

    private static async Task<Guid> CreateAccountAsync(
        HttpClient client,
        string name,
        string? systemKey)
    {
        var number = Interlocked.Increment(ref _counter);

        var response = await client.PostAsJsonAsync("/api/accounts", new
        {
            code = $"1{number}",
            name = $"{name} {number}",
            type = "Asset",
            isPostable = true,
            systemKey
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var account = await response.Content.ReadFromJsonAsync<AccountResponse>();

        Assert.NotNull(account);

        return account.Id;
    }
}
