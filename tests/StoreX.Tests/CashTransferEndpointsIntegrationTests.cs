using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class CashTransferEndpointsIntegrationTests
{
    private const string TransfersUrl = "/api/treasury/cash-transfers";

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private static int _counter = 7000;

    // ---------- Create ----------

    [Fact]
    public async Task Create_ShouldReturnCreatedDraft()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsJsonAsync(
            TransfersUrl, NewBody(setup, 250m));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var transfer = await response.Content.ReadFromJsonAsync<CashTransferResponse>();

        Assert.NotNull(transfer);
        Assert.Equal("TRF-000001", transfer.Number);
        Assert.Equal(DocumentStatus.Draft, transfer.Status);
        Assert.Equal(250m, transfer.Amount);
        Assert.Equal(setup.FromCashboxId, transfer.FromCashboxId);
        Assert.Equal(setup.ToCashboxId, transfer.ToCashboxId);
    }

    [Fact]
    public async Task Create_WithZeroAmount_ShouldReturnBadRequest()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsJsonAsync(
            TransfersUrl, NewBody(setup, 0m));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_BetweenTheSameCashbox_ShouldReturnBadRequest()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsJsonAsync(TransfersUrl, new
        {
            date = Today,
            fromCashboxId = setup.FromCashboxId,
            toCashboxId = setup.FromCashboxId,
            amount = 100m
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithUnknownDestination_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsJsonAsync(TransfersUrl, new
        {
            date = Today,
            fromCashboxId = setup.FromCashboxId,
            toCashboxId = Guid.NewGuid(),
            amount = 100m
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(TreasuryErrors.CashboxNotFoundCode, await CodeAsync(response));
    }

    // ---------- Get / List ----------

    [Fact]
    public async Task GetById_WithUnknownId_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.GetAsync($"{TransfersUrl}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetById_ShouldReturnTheTransfer()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateTransferAsync(setup);

        var response = await setup.Client.GetAsync($"{TransfersUrl}/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var transfer = await response.Content.ReadFromJsonAsync<CashTransferResponse>();

        Assert.NotNull(transfer);
        Assert.Equal(created.Id, transfer.Id);
        Assert.Equal(created.Number, transfer.Number);
    }

    [Fact]
    public async Task GetAll_ShouldPageAndFilterByStatus()
    {
        using var setup = await NewSetupAsync();
        var first = await CreateTransferAsync(setup);
        await CreateTransferAsync(setup);
        await setup.Client.PostAsync($"{TransfersUrl}/{first.Id}/confirm", null);

        var all = await setup.Client.GetFromJsonAsync<PagedResult<CashTransferResponse>>(
            $"{TransfersUrl}?pageNumber=1&pageSize=1");
        var confirmed = await setup.Client.GetFromJsonAsync<PagedResult<CashTransferResponse>>(
            $"{TransfersUrl}?status=2");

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
        var created = await CreateTransferAsync(setup);

        var response = await setup.Client.PutAsJsonAsync(
            $"{TransfersUrl}/{created.Id}", NewBody(setup, 55.5m, "Changed"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var updated = await response.Content.ReadFromJsonAsync<CashTransferResponse>();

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
            $"{TransfersUrl}/{Guid.NewGuid()}", NewBody(setup, 10m));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Update_WhenConfirmed_ShouldReturnConflict()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateTransferAsync(setup);
        await setup.Client.PostAsync($"{TransfersUrl}/{created.Id}/confirm", null);

        var response = await setup.Client.PutAsJsonAsync(
            $"{TransfersUrl}/{created.Id}", NewBody(setup, 10m));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(TreasuryErrors.DocumentNotDraftCode, await CodeAsync(response));
    }

    [Fact]
    public async Task Delete_ShouldRemoveTheDraft()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateTransferAsync(setup);

        var response = await setup.Client.DeleteAsync($"{TransfersUrl}/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var after = await setup.Client.GetAsync($"{TransfersUrl}/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, after.StatusCode);
    }

    [Fact]
    public async Task Delete_WithUnknownId_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.DeleteAsync($"{TransfersUrl}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---------- Confirm ----------

    [Fact]
    public async Task Confirm_ShouldReturnConfirmedTransferWithJournalEntry()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateTransferAsync(setup);

        var response = await setup.Client.PostAsync(
            $"{TransfersUrl}/{created.Id}/confirm", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var confirmed = await response.Content.ReadFromJsonAsync<CashTransferResponse>();

        Assert.NotNull(confirmed);
        Assert.Equal(DocumentStatus.Confirmed, confirmed.Status);
        Assert.NotNull(confirmed.JournalEntryId);
        Assert.NotNull(confirmed.ConfirmedAtUtc);
    }

    [Fact]
    public async Task Confirm_Twice_ShouldReturnConflict()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateTransferAsync(setup);
        await setup.Client.PostAsync($"{TransfersUrl}/{created.Id}/confirm", null);

        var second = await setup.Client.PostAsync(
            $"{TransfersUrl}/{created.Id}/confirm", null);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Confirm_WithUnknownId_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsync(
            $"{TransfersUrl}/{Guid.NewGuid()}/confirm", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---------- Reverse ----------

    [Fact]
    public async Task Reverse_ShouldReturnReversedTransfer()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateTransferAsync(setup);
        await setup.Client.PostAsync($"{TransfersUrl}/{created.Id}/confirm", null);

        var response = await setup.Client.PostAsJsonAsync(
            $"{TransfersUrl}/{created.Id}/reverse",
            new { reason = "  Wrong amount  " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var reversed = await response.Content.ReadFromJsonAsync<CashTransferResponse>();

        Assert.NotNull(reversed);
        Assert.Equal(DocumentStatus.Reversed, reversed.Status);
        Assert.NotNull(reversed.ReversalJournalEntryId);
        Assert.Equal("Wrong amount", reversed.ReversalReason);
    }

    [Fact]
    public async Task Reverse_WhenDraft_ShouldReturnConflict()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateTransferAsync(setup);

        var response = await setup.Client.PostAsJsonAsync(
            $"{TransfersUrl}/{created.Id}/reverse", new { reason = "Reason" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(TreasuryErrors.DocumentNotConfirmedCode, await CodeAsync(response));
    }

    [Fact]
    public async Task Reverse_WithBlankReason_ShouldReturnBadRequest()
    {
        using var setup = await NewSetupAsync();
        var created = await CreateTransferAsync(setup);
        await setup.Client.PostAsync($"{TransfersUrl}/{created.Id}/confirm", null);

        var response = await setup.Client.PostAsJsonAsync(
            $"{TransfersUrl}/{created.Id}/reverse", new { reason = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---------- Helpers ----------

    private sealed class Setup : IDisposable
    {
        public required StoreXApiFactory Factory { get; init; }
        public required HttpClient Client { get; init; }
        public required Guid FromCashboxId { get; init; }
        public required Guid ToCashboxId { get; init; }

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }

    private static async Task<Setup> NewSetupAsync()
    {
        var factory = new StoreXApiFactory();
        var client = factory.CreateClient();

        // An open period that covers today (transfers and reversals use today).
        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();

            context.AccountingPeriods.Add(new AccountingPeriod(
                $"Year {Today.Year}",
                new DateOnly(Today.Year, 1, 1),
                new DateOnly(Today.Year, 12, 31)));

            await context.SaveChangesAsync();
        }

        var fromCashbox = await CreateCashboxAsync(client);
        var toCashbox = await CreateCashboxAsync(client);

        return new Setup
        {
            Factory = factory,
            Client = client,
            FromCashboxId = fromCashbox,
            ToCashboxId = toCashbox
        };
    }

    // Each cashbox gets its own branch and its own ledger account.
    private static async Task<Guid> CreateCashboxAsync(HttpClient client)
    {
        var branchId = await CreateBranchAsync(client);
        var accountId = await CreateAccountAsync(client);

        var response = await client.PostAsJsonAsync("/api/treasury/cashboxes", new
        {
            code = $"CB-{Interlocked.Increment(ref _counter)}",
            name = "Cashbox",
            branchId,
            accountId
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var cashbox = await response.Content.ReadFromJsonAsync<CashboxResponse>();

        Assert.NotNull(cashbox);

        return cashbox.Id;
    }

    private static object NewBody(Setup setup, decimal amount, string? description = "Test")
    {
        return new
        {
            date = Today,
            fromCashboxId = setup.FromCashboxId,
            toCashboxId = setup.ToCashboxId,
            amount,
            description
        };
    }

    private static async Task<CashTransferResponse> CreateTransferAsync(
        Setup setup,
        decimal amount = 100m)
    {
        var response = await setup.Client.PostAsJsonAsync(
            TransfersUrl, NewBody(setup, amount));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var transfer = await response.Content.ReadFromJsonAsync<CashTransferResponse>();

        Assert.NotNull(transfer);

        return transfer;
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

    private static async Task<Guid> CreateAccountAsync(HttpClient client)
    {
        var number = Interlocked.Increment(ref _counter);

        var response = await client.PostAsJsonAsync("/api/accounts", new
        {
            code = $"1{number}",
            name = $"Cash account {number}",
            type = "Asset",
            isPostable = true
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var account = await response.Content.ReadFromJsonAsync<AccountResponse>();

        Assert.NotNull(account);

        return account.Id;
    }
}
