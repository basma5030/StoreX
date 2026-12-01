using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Treasury.Contracts;

namespace StoreX.Tests;

public class TreasuryBalanceEndpointsIntegrationTests
{
    private const int CashboxType = 1;
    private const int BankAccountType = 2;

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private static int _counter = 9000;

    // ---------- Single balances ----------

    [Fact]
    public async Task CashboxBalance_WithoutEntries_ShouldBeZero()
    {
        using var setup = await NewSetupAsync();

        var balance = await GetBalanceAsync(
            setup, $"/api/treasury/cashboxes/{setup.CashboxId}/balance");

        Assert.Equal(setup.CashboxId, balance.TreasuryAccountId);
        Assert.Equal(0m, balance.Balance);
    }

    [Fact]
    public async Task CashboxBalance_WithUnknownId_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.GetAsync(
            $"/api/treasury/cashboxes/{Guid.NewGuid()}/balance");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task BankAccountBalance_WithUnknownId_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.GetAsync(
            $"/api/treasury/bank-accounts/{Guid.NewGuid()}/balance");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---------- Balances follow the documents ----------

    [Fact]
    public async Task CashboxBalance_ShouldFollowReceiptConfirmAndReverse()
    {
        using var setup = await NewSetupAsync();
        var url = $"/api/treasury/cashboxes/{setup.CashboxId}/balance";

        var receiptId = await ConfirmReceiptAsync(setup, 100m, CashboxType, setup.CashboxId);

        Assert.Equal(100m, (await GetBalanceAsync(setup, url)).Balance);

        var reverse = await setup.Client.PostAsJsonAsync(
            $"/api/treasury/receipts/{receiptId}/reverse", new { reason = "Mistake" });
        Assert.Equal(HttpStatusCode.OK, reverse.StatusCode);

        Assert.Equal(0m, (await GetBalanceAsync(setup, url)).Balance);
    }

    [Fact]
    public async Task CashboxBalance_ShouldDropAfterAPayment()
    {
        using var setup = await NewSetupAsync();
        var url = $"/api/treasury/cashboxes/{setup.CashboxId}/balance";

        await ConfirmReceiptAsync(setup, 500m, CashboxType, setup.CashboxId);
        await ConfirmPaymentAsync(setup, 200m, CashboxType, setup.CashboxId);

        Assert.Equal(300m, (await GetBalanceAsync(setup, url)).Balance);
    }

    [Fact]
    public async Task BankAccountBalance_ShouldFollowAReceiptIntoTheBank()
    {
        using var setup = await NewSetupAsync();

        await ConfirmReceiptAsync(setup, 750m, BankAccountType, setup.BankAccountId);

        var bank = await GetBalanceAsync(
            setup, $"/api/treasury/bank-accounts/{setup.BankAccountId}/balance");
        var cashbox = await GetBalanceAsync(
            setup, $"/api/treasury/cashboxes/{setup.CashboxId}/balance");

        Assert.Equal(750m, bank.Balance);
        Assert.Equal(0m, cashbox.Balance);
    }

    [Fact]
    public async Task CashTransfer_ShouldMoveMoneyBetweenTheTwoCashboxes()
    {
        using var setup = await NewSetupAsync();
        var otherCashboxId = await CreateCashboxAsync(setup.Client);

        await ConfirmReceiptAsync(setup, 400m, CashboxType, setup.CashboxId);

        var transfer = await setup.Client.PostAsJsonAsync("/api/treasury/cash-transfers", new
        {
            date = Today,
            fromCashboxId = setup.CashboxId,
            toCashboxId = otherCashboxId,
            amount = 150m
        });
        Assert.Equal(HttpStatusCode.Created, transfer.StatusCode);

        var created = await transfer.Content.ReadFromJsonAsync<CashTransferResponse>();
        Assert.NotNull(created);

        var confirm = await setup.Client.PostAsync(
            $"/api/treasury/cash-transfers/{created.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var from = await GetBalanceAsync(
            setup, $"/api/treasury/cashboxes/{setup.CashboxId}/balance");
        var to = await GetBalanceAsync(
            setup, $"/api/treasury/cashboxes/{otherCashboxId}/balance");

        Assert.Equal(250m, from.Balance);
        Assert.Equal(150m, to.Balance);
    }

    [Fact]
    public async Task Balance_WithAnEarlierAsOfDate_ShouldNotCountTodaysReceipt()
    {
        using var setup = await NewSetupAsync();

        await ConfirmReceiptAsync(setup, 100m, CashboxType, setup.CashboxId);

        var yesterday = Today.AddDays(-1);
        var before = await GetBalanceAsync(
            setup,
            $"/api/treasury/cashboxes/{setup.CashboxId}/balance?asOfDate={yesterday:yyyy-MM-dd}");
        var today = await GetBalanceAsync(
            setup,
            $"/api/treasury/cashboxes/{setup.CashboxId}/balance?asOfDate={Today:yyyy-MM-dd}");

        Assert.Equal(0m, before.Balance);
        Assert.Equal(100m, today.Balance);
    }

    // ---------- List ----------

    [Fact]
    public async Task List_ShouldReturnEveryAccountAndFilterByType()
    {
        using var setup = await NewSetupAsync();

        await ConfirmReceiptAsync(setup, 100m, CashboxType, setup.CashboxId);

        var all = await setup.Client.GetFromJsonAsync<List<TreasuryBalanceResponse>>(
            "/api/treasury/balances");
        var banks = await setup.Client.GetFromJsonAsync<List<TreasuryBalanceResponse>>(
            $"/api/treasury/balances?type={BankAccountType}");

        Assert.NotNull(all);
        Assert.Equal(2, all.Count);
        Assert.Equal(100m, all.Single(b => b.TreasuryAccountId == setup.CashboxId).Balance);
        Assert.Equal(0m, all.Single(b => b.TreasuryAccountId == setup.BankAccountId).Balance);

        Assert.NotNull(banks);
        Assert.Equal(setup.BankAccountId, Assert.Single(banks).TreasuryAccountId);
    }

    // ---------- Helpers ----------

    private sealed class Setup : IDisposable
    {
        public required StoreXApiFactory Factory { get; init; }
        public required HttpClient Client { get; init; }
        public required Guid BranchId { get; init; }
        public required Guid CashboxId { get; init; }
        public required Guid BankAccountId { get; init; }
        public required Guid CustomerId { get; init; }
        public required Guid SupplierId { get; init; }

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

        // An open period that covers today.
        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();

            context.AccountingPeriods.Add(new AccountingPeriod(
                $"Year {Today.Year}",
                new DateOnly(Today.Year, 1, 1),
                new DateOnly(Today.Year, 12, 31)));

            await context.SaveChangesAsync();
        }

        await CreateAccountAsync(client, "Receivables", "Asset", "Receivables");
        await CreateAccountAsync(client, "Payables", "Liability", "Payables");

        var branchId = await CreateBranchAsync(client);
        var cashAccountId = await CreateAccountAsync(client, "Cash", "Asset", null);
        var cashboxId = await CreateCashboxAsync(client, branchId, cashAccountId);

        var bankLedgerId = await CreateAccountAsync(client, "Bank", "Asset", null);

        var bankResponse = await client.PostAsJsonAsync("/api/treasury/bank-accounts", new
        {
            code = $"BA-{Interlocked.Increment(ref _counter)}",
            name = "Main Account",
            bankName = "National Bank",
            accountNumber = "123456",
            accountId = bankLedgerId
        });

        Assert.Equal(HttpStatusCode.Created, bankResponse.StatusCode);

        var bank = await bankResponse.Content.ReadFromJsonAsync<BankAccountResponse>();
        Assert.NotNull(bank);

        var customerResponse = await client.PostAsJsonAsync("/api/parties/customers", new
        {
            code = $"CUS-{Interlocked.Increment(ref _counter)}",
            name = "Test Customer"
        });
        Assert.Equal(HttpStatusCode.Created, customerResponse.StatusCode);

        var customer = await customerResponse.Content.ReadFromJsonAsync<PartyResponse>();
        Assert.NotNull(customer);

        var supplierResponse = await client.PostAsJsonAsync("/api/parties/suppliers", new
        {
            code = $"SUP-{Interlocked.Increment(ref _counter)}",
            name = "Test Supplier"
        });
        Assert.Equal(HttpStatusCode.Created, supplierResponse.StatusCode);

        var supplier = await supplierResponse.Content.ReadFromJsonAsync<PartyResponse>();
        Assert.NotNull(supplier);

        return new Setup
        {
            Factory = factory,
            Client = client,
            BranchId = branchId,
            CashboxId = cashboxId,
            BankAccountId = bank.Id,
            CustomerId = customer.Id,
            SupplierId = supplier.Id
        };
    }

    private static async Task<Guid> ConfirmReceiptAsync(
        Setup setup,
        decimal amount,
        int treasuryAccountType,
        Guid treasuryAccountId)
    {
        var create = await setup.Client.PostAsJsonAsync("/api/treasury/receipts", new
        {
            branchId = setup.BranchId,
            date = Today,
            treasuryAccountType,
            treasuryAccountId,
            customerId = setup.CustomerId,
            amount
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var receipt = await create.Content.ReadFromJsonAsync<ReceiptResponse>();
        Assert.NotNull(receipt);

        var confirm = await setup.Client.PostAsync(
            $"/api/treasury/receipts/{receipt.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        return receipt.Id;
    }

    private static async Task ConfirmPaymentAsync(
        Setup setup,
        decimal amount,
        int treasuryAccountType,
        Guid treasuryAccountId)
    {
        var create = await setup.Client.PostAsJsonAsync("/api/treasury/payments", new
        {
            branchId = setup.BranchId,
            date = Today,
            treasuryAccountType,
            treasuryAccountId,
            supplierId = setup.SupplierId,
            amount
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var payment = await create.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(payment);

        var confirm = await setup.Client.PostAsync(
            $"/api/treasury/payments/{payment.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
    }

    private static async Task<TreasuryBalanceResponse> GetBalanceAsync(
        Setup setup,
        string url)
    {
        var response = await setup.Client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var balance = await response.Content.ReadFromJsonAsync<TreasuryBalanceResponse>();

        Assert.NotNull(balance);

        return balance;
    }

    // A cashbox in its own new branch, with its own ledger account.
    private static async Task<Guid> CreateCashboxAsync(HttpClient client)
    {
        var branchId = await CreateBranchAsync(client);
        var accountId = await CreateAccountAsync(client, "Cash", "Asset", null);

        return await CreateCashboxAsync(client, branchId, accountId);
    }

    private static async Task<Guid> CreateCashboxAsync(
        HttpClient client,
        Guid branchId,
        Guid accountId)
    {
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
        string type,
        string? systemKey)
    {
        var number = Interlocked.Increment(ref _counter);

        var response = await client.PostAsJsonAsync("/api/accounts", new
        {
            code = $"{(type == "Liability" ? 2 : 1)}{number}",
            name = $"{name} {number}",
            type,
            isPostable = true,
            systemKey
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var account = await response.Content.ReadFromJsonAsync<AccountResponse>();

        Assert.NotNull(account);

        return account.Id;
    }
}
