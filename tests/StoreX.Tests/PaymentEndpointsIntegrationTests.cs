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

public class PaymentEndpointsIntegrationTests
{
    private const string PaymentsUrl = "/api/treasury/payments";
    private const int CashboxType = 1;

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private static int _counter = 5000;

    // ---------- Create ----------

    [Fact]
    public async Task Create_ShouldReturnCreatedDraft()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsJsonAsync(
            PaymentsUrl, NewBody(setup, 250m));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        var payment = await response.Content.ReadFromJsonAsync<PaymentResponse>();

        Assert.NotNull(payment);
        Assert.Equal("PAY-000001", payment.Number);
        Assert.Equal(DocumentStatus.Draft, payment.Status);
        Assert.Equal(250m, payment.Amount);
        Assert.Equal(setup.SupplierId, payment.SupplierId);
    }

    [Fact]
    public async Task Create_WithZeroAmount_ShouldReturnBadRequest()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsJsonAsync(
            PaymentsUrl, NewBody(setup, 0m));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithUnknownSupplier_ShouldReturnBadRequest()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsJsonAsync(PaymentsUrl, new
        {
            branchId = setup.BranchId,
            date = Today,
            treasuryAccountType = CashboxType,
            treasuryAccountId = setup.CashboxId,
            supplierId = Guid.NewGuid(),
            amount = 100m
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(TreasuryErrors.PartyNotFoundCode, await CodeAsync(response));
    }

    // ---------- Get / List ----------

    [Fact]
    public async Task GetById_WithUnknownId_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.GetAsync($"{PaymentsUrl}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetById_ShouldReturnThePayment()
    {
        using var setup = await NewSetupAsync();
        var created = await CreatePaymentAsync(setup);

        var response = await setup.Client.GetAsync($"{PaymentsUrl}/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payment = await response.Content.ReadFromJsonAsync<PaymentResponse>();

        Assert.NotNull(payment);
        Assert.Equal(created.Id, payment.Id);
        Assert.Equal(created.Number, payment.Number);
    }

    [Fact]
    public async Task GetAll_ShouldPageAndFilterByStatus()
    {
        using var setup = await NewSetupAsync();
        var first = await CreatePaymentAsync(setup);
        await CreatePaymentAsync(setup);
        await setup.Client.PostAsync($"{PaymentsUrl}/{first.Id}/confirm", null);

        var all = await setup.Client.GetFromJsonAsync<PagedResult<PaymentResponse>>(
            $"{PaymentsUrl}?pageNumber=1&pageSize=1");
        var confirmed = await setup.Client.GetFromJsonAsync<PagedResult<PaymentResponse>>(
            $"{PaymentsUrl}?status=2");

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
        var created = await CreatePaymentAsync(setup);

        var response = await setup.Client.PutAsJsonAsync(
            $"{PaymentsUrl}/{created.Id}", NewUpdateBody(setup, 55.5m, "Changed"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var updated = await response.Content.ReadFromJsonAsync<PaymentResponse>();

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
            $"{PaymentsUrl}/{Guid.NewGuid()}", NewUpdateBody(setup, 10m, null));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Update_WhenConfirmed_ShouldReturnConflict()
    {
        using var setup = await NewSetupAsync();
        var created = await CreatePaymentAsync(setup);
        await setup.Client.PostAsync($"{PaymentsUrl}/{created.Id}/confirm", null);

        var response = await setup.Client.PutAsJsonAsync(
            $"{PaymentsUrl}/{created.Id}", NewUpdateBody(setup, 10m, null));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(TreasuryErrors.DocumentNotDraftCode, await CodeAsync(response));
    }

    [Fact]
    public async Task Delete_ShouldRemoveTheDraft()
    {
        using var setup = await NewSetupAsync();
        var created = await CreatePaymentAsync(setup);

        var response = await setup.Client.DeleteAsync($"{PaymentsUrl}/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var after = await setup.Client.GetAsync($"{PaymentsUrl}/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, after.StatusCode);
    }

    [Fact]
    public async Task Delete_WithUnknownId_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.DeleteAsync($"{PaymentsUrl}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---------- Confirm ----------

    [Fact]
    public async Task Confirm_ShouldReturnConfirmedPaymentWithJournalEntry()
    {
        using var setup = await NewSetupAsync();
        var created = await CreatePaymentAsync(setup);

        var response = await setup.Client.PostAsync(
            $"{PaymentsUrl}/{created.Id}/confirm", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var confirmed = await response.Content.ReadFromJsonAsync<PaymentResponse>();

        Assert.NotNull(confirmed);
        Assert.Equal(DocumentStatus.Confirmed, confirmed.Status);
        Assert.NotNull(confirmed.JournalEntryId);
        Assert.NotNull(confirmed.ConfirmedAtUtc);
    }

    [Fact]
    public async Task Confirm_Twice_ShouldReturnConflict()
    {
        using var setup = await NewSetupAsync();
        var created = await CreatePaymentAsync(setup);
        await setup.Client.PostAsync($"{PaymentsUrl}/{created.Id}/confirm", null);

        var second = await setup.Client.PostAsync(
            $"{PaymentsUrl}/{created.Id}/confirm", null);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Confirm_WithUnknownId_ShouldReturnNotFound()
    {
        using var setup = await NewSetupAsync();

        var response = await setup.Client.PostAsync(
            $"{PaymentsUrl}/{Guid.NewGuid()}/confirm", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Confirm_WithoutPayablesAccount_ShouldReturnBadRequestAndStayDraft()
    {
        using var setup = await NewSetupAsync(withPayables: false);
        var created = await CreatePaymentAsync(setup);

        var response = await setup.Client.PostAsync(
            $"{PaymentsUrl}/{created.Id}/confirm", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(TreasuryErrors.SystemAccountMissingCode, await CodeAsync(response));

        var after = await setup.Client.GetFromJsonAsync<PaymentResponse>(
            $"{PaymentsUrl}/{created.Id}");

        Assert.NotNull(after);
        Assert.Equal(DocumentStatus.Draft, after.Status);
    }

    // ---------- Reverse ----------

    [Fact]
    public async Task Reverse_ShouldReturnReversedPayment()
    {
        using var setup = await NewSetupAsync();
        var created = await CreatePaymentAsync(setup);
        await setup.Client.PostAsync($"{PaymentsUrl}/{created.Id}/confirm", null);

        var response = await setup.Client.PostAsJsonAsync(
            $"{PaymentsUrl}/{created.Id}/reverse",
            new { reason = "  Wrong supplier  " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var reversed = await response.Content.ReadFromJsonAsync<PaymentResponse>();

        Assert.NotNull(reversed);
        Assert.Equal(DocumentStatus.Reversed, reversed.Status);
        Assert.NotNull(reversed.ReversalJournalEntryId);
        Assert.Equal("Wrong supplier", reversed.ReversalReason);
    }

    [Fact]
    public async Task Reverse_WhenDraft_ShouldReturnConflict()
    {
        using var setup = await NewSetupAsync();
        var created = await CreatePaymentAsync(setup);

        var response = await setup.Client.PostAsJsonAsync(
            $"{PaymentsUrl}/{created.Id}/reverse", new { reason = "Reason" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(TreasuryErrors.DocumentNotConfirmedCode, await CodeAsync(response));
    }

    [Fact]
    public async Task Reverse_WithBlankReason_ShouldReturnBadRequest()
    {
        using var setup = await NewSetupAsync();
        var created = await CreatePaymentAsync(setup);
        await setup.Client.PostAsync($"{PaymentsUrl}/{created.Id}/confirm", null);

        var response = await setup.Client.PostAsJsonAsync(
            $"{PaymentsUrl}/{created.Id}/reverse", new { reason = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---------- Supplier balance ----------

    [Fact]
    public async Task SupplierBalance_ShouldFollowConfirmAndReverse()
    {
        using var setup = await NewSetupAsync();
        var created = await CreatePaymentAsync(setup, 100m);

        Assert.Equal(0m, await GetBalanceAsync(setup));

        await setup.Client.PostAsync($"{PaymentsUrl}/{created.Id}/confirm", null);

        // We paid the supplier 100, so the supplier owes us 100: balance is +100.
        Assert.Equal(100m, await GetBalanceAsync(setup));

        await setup.Client.PostAsJsonAsync(
            $"{PaymentsUrl}/{created.Id}/reverse", new { reason = "Mistake" });

        Assert.Equal(0m, await GetBalanceAsync(setup));
    }

    // ---------- Helpers ----------

    private sealed class Setup : IDisposable
    {
        public required StoreXApiFactory Factory { get; init; }
        public required HttpClient Client { get; init; }
        public required Guid BranchId { get; init; }
        public required Guid CashboxId { get; init; }
        public required Guid SupplierId { get; init; }

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }

    private static async Task<Setup> NewSetupAsync(bool withPayables = true)
    {
        var factory = new StoreXApiFactory();
        var client = factory.CreateClient();

        // An open period that covers today (payments and reversals use today).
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
        var cashAccountId = await CreateAccountAsync(client, "Cash", "Asset", null);

        if (withPayables)
            await CreateAccountAsync(client, "Payables", "Liability", "Payables");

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
            CashboxId = cashbox.Id,
            SupplierId = supplier.Id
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
            supplierId = setup.SupplierId,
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
            supplierId = setup.SupplierId,
            amount,
            description
        };
    }

    private static async Task<PaymentResponse> CreatePaymentAsync(
        Setup setup,
        decimal amount = 100m)
    {
        var response = await setup.Client.PostAsJsonAsync(
            PaymentsUrl, NewBody(setup, amount));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var payment = await response.Content.ReadFromJsonAsync<PaymentResponse>();

        Assert.NotNull(payment);

        return payment;
    }

    private static async Task<decimal> GetBalanceAsync(Setup setup)
    {
        var response = await setup.Client.GetAsync(
            $"/api/parties/suppliers/{setup.SupplierId}/balance" +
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
