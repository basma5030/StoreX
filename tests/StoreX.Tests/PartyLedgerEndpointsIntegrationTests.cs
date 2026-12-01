using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Modules.Parties.Contracts;

namespace StoreX.Tests;

public class PartyLedgerEndpointsIntegrationTests
{
    // ---------- Validation and not found ----------

    [Theory]
    [InlineData("customers")]
    [InlineData("suppliers")]
    public async Task Balance_ForUnknownParty_ShouldReturnNotFound(string route)
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(
            $"/api/parties/{route}/{Guid.NewGuid()}/balance?asOfDate=2026-01-31");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Balance_WithoutAsOfDate_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var party = await CreatePartyAsync(client, "customers", "C-001");

        var response = await client.GetAsync(
            $"/api/parties/customers/{party.Id}/balance");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Statement_WithoutDates_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var party = await CreatePartyAsync(client, "customers", "C-001");

        var response = await client.GetAsync(
            $"/api/parties/customers/{party.Id}/statement");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Statement_WithStartAfterEnd_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var party = await CreatePartyAsync(client, "customers", "C-001");

        var response = await client.GetAsync(
            $"/api/parties/customers/{party.Id}/statement" +
            "?fromDate=2026-02-01&toDate=2026-01-01");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Balance_ForPartyOfTheOtherType_ShouldReturnNotFound()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var customer = await CreatePartyAsync(client, "customers", "C-001");

        var response = await client.GetAsync(
            $"/api/parties/suppliers/{customer.Id}/balance?asOfDate=2026-01-31");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---------- Customer with a reversed entry ----------

    [Fact]
    public async Task Balance_ShouldFollowEntriesAndCancelTheReversal()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var customer = await CreatePartyAsync(client, "customers", "C-001");
        await SeedCustomerLedgerAsync(factory, customer.Id);

        // After the invoice (100) and the collection (40).
        var afterCollection = await GetBalanceAsync(
            client, "customers", customer.Id, "2026-01-15");

        Assert.Equal(100m, afterCollection.TotalDebit);
        Assert.Equal(60m, afterCollection.Balance);

        // After the reversal of the collection: back to 100.
        var afterReversal = await GetBalanceAsync(
            client, "customers", customer.Id, "2026-01-31");

        Assert.Equal(140m, afterReversal.TotalDebit);
        Assert.Equal(40m, afterReversal.TotalCredit);
        Assert.Equal(100m, afterReversal.Balance);
    }

    [Fact]
    public async Task Statement_ShouldListTheReversalAndEndWithTheClosingBalance()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var customer = await CreatePartyAsync(client, "customers", "C-001");
        await SeedCustomerLedgerAsync(factory, customer.Id);

        var statement = await GetStatementAsync(
            client, "customers", customer.Id, "2026-01-01", "2026-01-31");

        Assert.Equal(PartyType.Customer, statement.PartyType);
        Assert.Equal(0m, statement.OpeningBalance);
        Assert.Equal(3, statement.Lines.Count);

        Assert.Equal(100m, statement.Lines[0].RunningBalance);
        Assert.Equal(60m, statement.Lines[1].RunningBalance);
        Assert.Equal(100m, statement.Lines[2].RunningBalance);

        Assert.False(statement.Lines[1].IsReversal);
        Assert.True(statement.Lines[2].IsReversal);

        Assert.Equal(100m, statement.ClosingBalance);
    }

    [Fact]
    public async Task Statement_ShouldStartFromTheOpeningBalanceOfThePeriod()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var customer = await CreatePartyAsync(client, "customers", "C-001");
        await SeedCustomerLedgerAsync(factory, customer.Id);

        // Starts on 12 Jan: the invoice and the collection are opening.
        var statement = await GetStatementAsync(
            client, "customers", customer.Id, "2026-01-12", "2026-01-31");

        Assert.Equal(60m, statement.OpeningBalance);

        var line = Assert.Single(statement.Lines);
        Assert.True(line.IsReversal);

        Assert.Equal(100m, statement.ClosingBalance);
    }

    // ---------- Supplier ----------

    [Fact]
    public async Task SupplierBalance_ShouldBeNegativeWhenTheCompanyOwesTheSupplier()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var supplier = await CreatePartyAsync(client, "suppliers", "S-001");

        await SeedSupplierPurchaseAsync(factory, supplier.Id);

        var balance = await GetBalanceAsync(
            client, "suppliers", supplier.Id, "2026-01-31");

        Assert.Equal(PartyType.Supplier, balance.PartyType);
        Assert.Equal(-200m, balance.Balance);
    }

    // ---------- Archived party ----------

    [Fact]
    public async Task Balance_ForAnArchivedParty_ShouldStillBeReturned()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var supplier = await CreatePartyAsync(client, "suppliers", "S-001");

        await SeedSupplierPurchaseAsync(factory, supplier.Id);

        var archive = await client.PostAsync(
            $"/api/parties/suppliers/{supplier.Id}/archive", null);

        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);

        var balance = await GetBalanceAsync(
            client, "suppliers", supplier.Id, "2026-01-31");

        Assert.Equal(-200m, balance.Balance);
    }
    // ---------- Helpers ----------

    private static async Task<PartyResponse> CreatePartyAsync(
        HttpClient client,
        string route,
        string code)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/parties/{route}", new { code, name = "Test Party" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var party = await response.Content.ReadFromJsonAsync<PartyResponse>();

        Assert.NotNull(party);

        return party;
    }

    private static async Task<PartyBalanceResponse> GetBalanceAsync(
        HttpClient client,
        string route,
        Guid id,
        string asOfDate)
    {
        var response = await client.GetAsync(
            $"/api/parties/{route}/{id}/balance?asOfDate={asOfDate}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var balance = await response.Content
            .ReadFromJsonAsync<PartyBalanceResponse>();

        Assert.NotNull(balance);

        return balance;
    }

    private static async Task<PartyStatementResponse> GetStatementAsync(
        HttpClient client,
        string route,
        Guid id,
        string fromDate,
        string toDate)
    {
        var response = await client.GetAsync(
            $"/api/parties/{route}/{id}/statement" +
            $"?fromDate={fromDate}&toDate={toDate}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var statement = await response.Content
            .ReadFromJsonAsync<PartyStatementResponse>();

        Assert.NotNull(statement);

        return statement;
    }

    // 5 Jan: invoice, customer debit 100.
    // 10 Jan: collection, customer credit 40.
    // 20 Jan: reversal of the collection, customer debit 40.
    private static async Task SeedCustomerLedgerAsync(
        StoreXApiFactory factory,
        Guid customerId)
    {
        using var scope = factory.Services.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<StoreXDbContext>();

        var receivables = new Account("1200", "Receivables", AccountType.Asset, true);
        var cash = new Account("1100", "Cash", AccountType.Asset, true);
        var sales = new Account("4100", "Sales", AccountType.Revenue, true);

        context.Accounts.AddRange(receivables, cash, sales);

        var branchId = Guid.NewGuid();
        var periodId = Guid.NewGuid();

        var invoice = new JournalEntry(
            branchId,
            new DateOnly(2026, 1, 5),
            periodId,
            "Invoice",
            Guid.NewGuid(),
            "Sales invoice",
            new[]
            {
                new JournalLine(receivables.Id, 100m, 0m,
                    PartyType.Customer, customerId, null),
                new JournalLine(sales.Id, 0m, 100m, null, null, null)
            });

        var collection = new JournalEntry(
            branchId,
            new DateOnly(2026, 1, 10),
            periodId,
            "Receipt",
            Guid.NewGuid(),
            "Customer collection",
            new[]
            {
                new JournalLine(cash.Id, 40m, 0m, null, null, null),
                new JournalLine(receivables.Id, 0m, 40m,
                    PartyType.Customer, customerId, null)
            });

        var reversal = new JournalEntry(
            branchId,
            new DateOnly(2026, 1, 20),
            periodId,
            "JournalReversal",
            collection.Id,
            "Reversal of the collection",
            new[]
            {
                new JournalLine(cash.Id, 0m, 40m, null, null, null),
                new JournalLine(receivables.Id, 40m, 0m,
                    PartyType.Customer, customerId, null)
            },
            collection.Id,
            "Collection entered by mistake");

        context.JournalEntries.AddRange(invoice, collection, reversal);

        await context.SaveChangesAsync();
    }

    // 8 Jan: purchase, supplier credit 200.
    private static async Task SeedSupplierPurchaseAsync(
        StoreXApiFactory factory,
        Guid supplierId)
    {
        using var scope = factory.Services.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<StoreXDbContext>();

        var purchases = new Account("5100", "Purchases", AccountType.Expense, true);
        var payables = new Account("2100", "Payables", AccountType.Liability, true);

        context.Accounts.AddRange(purchases, payables);

        context.JournalEntries.Add(new JournalEntry(
            Guid.NewGuid(),
            new DateOnly(2026, 1, 8),
            Guid.NewGuid(),
            "PurchaseInvoice",
            Guid.NewGuid(),
            "Purchase invoice",
            new[]
            {
                new JournalLine(purchases.Id, 200m, 0m, null, null, null),
                new JournalLine(payables.Id, 0m, 200m,
                    PartyType.Supplier, supplierId, null)
            }));

        await context.SaveChangesAsync();
    }
}
