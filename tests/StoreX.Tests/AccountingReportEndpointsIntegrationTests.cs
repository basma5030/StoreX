using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;

namespace StoreX.Tests;

public class AccountingReportEndpointsIntegrationTests
{
    private const string BaseUrl = "/api/accounting/reports";

    // ---------- Trial balance ----------

    [Fact]
    public async Task TrialBalance_WithoutDates_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{BaseUrl}/trial-balance");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task TrialBalance_WithStartAfterEnd_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(
            $"{BaseUrl}/trial-balance?fromDate=2026-02-01&toDate=2026-01-01");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task TrialBalance_WithData_ShouldReturnOkAndBalancedTotals()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        await SeedAsync(factory);

        var response = await client.GetAsync(
            $"{BaseUrl}/trial-balance?fromDate=2026-01-01&toDate=2026-01-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var report = await response.Content
            .ReadFromJsonAsync<TrialBalanceResponse>();

        Assert.NotNull(report);
        Assert.Equal(2, report.Lines.Count);
        Assert.Equal(100m, report.TotalPeriodDebit);
        Assert.Equal(100m, report.TotalPeriodCredit);
        Assert.Equal(0m, report.TotalClosingBalance);
    }

    // ---------- Account statement ----------

    [Fact]
    public async Task AccountStatement_ForUnknownAccount_ShouldReturnNotFound()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(
            $"{BaseUrl}/accounts/{Guid.NewGuid()}/statement" +
            "?fromDate=2026-01-01&toDate=2026-01-31");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AccountStatement_ShouldReturnMovementsAndClosingBalance()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var seeded = await SeedAsync(factory);

        var response = await client.GetAsync(
            $"{BaseUrl}/accounts/{seeded.CashId}/statement" +
            "?fromDate=2026-01-01&toDate=2026-01-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var statement = await response.Content
            .ReadFromJsonAsync<AccountStatementResponse>();

        Assert.NotNull(statement);
        Assert.Equal("1100", statement.Code);
        Assert.Equal(0m, statement.OpeningBalance);

        var line = Assert.Single(statement.Lines);
        Assert.Equal(100m, line.Debit);
        Assert.Equal(100m, line.RunningBalance);

        Assert.Equal(100m, statement.ClosingBalance);
    }

    // ---------- Party statement and balance ----------

    [Fact]
    public async Task PartyStatement_WithInvalidPartyType_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(
            $"{BaseUrl}/parties/Banana/{Guid.NewGuid()}/statement" +
            "?fromDate=2026-01-01&toDate=2026-01-31");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PartyStatement_ShouldReturnMovementsAndClosingBalance()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var customerId = Guid.NewGuid();
        await SeedAsync(factory, PartyType.Customer, customerId);

        var response = await client.GetAsync(
            $"{BaseUrl}/parties/customer/{customerId}/statement" +
            "?fromDate=2026-01-01&toDate=2026-01-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var statement = await response.Content
            .ReadFromJsonAsync<PartyStatementResponse>();

        Assert.NotNull(statement);
        Assert.Equal(PartyType.Customer, statement.PartyType);
        Assert.Equal(customerId, statement.PartyId);

        var line = Assert.Single(statement.Lines);
        Assert.Equal(100m, line.Debit);
        Assert.False(line.IsReversal);

        Assert.Equal(100m, statement.ClosingBalance);
    }

    [Fact]
    public async Task PartyBalance_ShouldReturnBalance()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var customerId = Guid.NewGuid();
        await SeedAsync(factory, PartyType.Customer, customerId);

        var response = await client.GetAsync(
            $"{BaseUrl}/parties/Customer/{customerId}/balance" +
            "?asOfDate=2026-01-31");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var balance = await response.Content
            .ReadFromJsonAsync<PartyBalanceResponse>();

        Assert.NotNull(balance);
        Assert.Equal(100m, balance.TotalDebit);
        Assert.Equal(0m, balance.TotalCredit);
        Assert.Equal(100m, balance.Balance);
    }

    [Fact]
    public async Task PartyBalance_WithoutAsOfDate_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(
            $"{BaseUrl}/parties/Customer/{Guid.NewGuid()}/balance");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---------- Helpers ----------

    private sealed record Seeded(Guid CashId, Guid SalesId);

    // Saves two accounts and one balanced entry on 5 Jan 2026:
    // Cash debit 100 (with the optional party) / Sales credit 100.
    private static async Task<Seeded> SeedAsync(
        StoreXApiFactory factory,
        PartyType? partyType = null,
        Guid? partyId = null)
    {
        using var scope = factory.Services.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<StoreXDbContext>();

        var cash = new Account("1100", "Cash", AccountType.Asset, true);
        var sales = new Account("4100", "Sales", AccountType.Revenue, true);

        context.Accounts.AddRange(cash, sales);

        context.JournalEntries.Add(new JournalEntry(
            Guid.NewGuid(),
            new DateOnly(2026, 1, 5),
            Guid.NewGuid(),
            "Manual",
            Guid.NewGuid(),
            "Test entry",
            new[]
            {
                new JournalLine(cash.Id, 100m, 0m, partyType, partyId, null),
                new JournalLine(sales.Id, 0m, 100m, null, null, null)
            }));

        await context.SaveChangesAsync();

        return new Seeded(cash.Id, sales.Id);
    }
}
