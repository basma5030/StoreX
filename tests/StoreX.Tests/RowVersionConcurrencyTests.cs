using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class RowVersionConcurrencyTests
{
    // Valid base64 that never equals a real row version in these tests.
    private const string StaleToken = "CQkJCQkJCQk=";

    // ---------- Account service ----------

    [Fact]
    public async Task Account_Update_WithStaleRowVersion_ShouldReturnConcurrencyErrorAndChangeNothing()
    {
        using var context = CreateContext();
        var service = new AccountService(context);
        var account = await CreateAccountAsync(service);

        var result = await service.UpdateAsync(
            account.Id,
            new UpdateAccountRequest("Renamed", true, StaleToken));

        Assert.True(result.IsFailure);
        Assert.Equal(AccountErrors.ConcurrencyCode, result.Error.Code);

        var stored = await context.Accounts.AsNoTracking().SingleAsync();
        Assert.Equal("Cash", stored.Name);
    }

    [Fact]
    public async Task Account_Update_WithCurrentRowVersion_ShouldSucceed()
    {
        using var context = CreateContext();
        var service = new AccountService(context);
        var account = await CreateAccountAsync(service);

        var result = await service.UpdateAsync(
            account.Id,
            new UpdateAccountRequest("Renamed", true, account.RowVersion));

        Assert.True(result.IsSuccess, result.Error.Description);
        Assert.Equal("Renamed", result.Value!.Name);
    }

    [Fact]
    public async Task Account_Update_WithoutRowVersion_ShouldStillSucceed()
    {
        using var context = CreateContext();
        var service = new AccountService(context);
        var account = await CreateAccountAsync(service);

        var result = await service.UpdateAsync(
            account.Id,
            new UpdateAccountRequest("Renamed", true));

        Assert.True(result.IsSuccess, result.Error.Description);
    }

    [Fact]
    public async Task Account_Update_WithInvalidRowVersion_ShouldFailValidation()
    {
        using var context = CreateContext();
        var service = new AccountService(context);
        var account = await CreateAccountAsync(service);

        var result = await service.UpdateAsync(
            account.Id,
            new UpdateAccountRequest("Renamed", true, "not base64!!"));

        Assert.True(result.IsFailure);
        Assert.Equal(AccountErrors.ValidationCode, result.Error.Code);
    }

    [Fact]
    public async Task Account_ChangeStatus_WithStaleRowVersion_ShouldReturnConcurrencyError()
    {
        using var context = CreateContext();
        var service = new AccountService(context);
        var account = await CreateAccountAsync(service);

        var result = await service.ChangeStatusAsync(
            account.Id, false, StaleToken);

        Assert.True(result.IsFailure);
        Assert.Equal(AccountErrors.ConcurrencyCode, result.Error.Code);

        var stored = await context.Accounts.AsNoTracking().SingleAsync();
        Assert.True(stored.IsActive);
    }

    [Fact]
    public async Task Account_ChangeStatus_WithCurrentRowVersion_ShouldSucceed()
    {
        using var context = CreateContext();
        var service = new AccountService(context);
        var account = await CreateAccountAsync(service);

        var result = await service.ChangeStatusAsync(
            account.Id, false, account.RowVersion);

        Assert.True(result.IsSuccess, result.Error.Description);
        Assert.False(result.Value!.IsActive);
    }

    // ---------- Accounting period service ----------

    [Fact]
    public async Task Period_Update_WithStaleRowVersion_ShouldReturnConcurrencyError()
    {
        using var context = CreateContext();
        var service = CreatePeriodService(context);
        var period = await CreatePeriodAsync(service);

        var result = await service.UpdateAsync(
            period.Id,
            new UpdateAccountingPeriodRequest(
                "Renamed",
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 1, 31),
                StaleToken));

        Assert.True(result.IsFailure);
        Assert.Equal(AccountingPeriodErrors.ConcurrencyCode, result.Error.Code);

        var stored = await context.AccountingPeriods.AsNoTracking().SingleAsync();
        Assert.Equal("January", stored.Name);
    }

    [Fact]
    public async Task Period_Update_WithCurrentRowVersion_ShouldSucceed()
    {
        using var context = CreateContext();
        var service = CreatePeriodService(context);
        var period = await CreatePeriodAsync(service);

        var result = await service.UpdateAsync(
            period.Id,
            new UpdateAccountingPeriodRequest(
                "Renamed",
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 1, 31),
                period.RowVersion));

        Assert.True(result.IsSuccess, result.Error.Description);
        Assert.Equal("Renamed", result.Value!.Name);
    }

    // ---------- HTTP ----------

    [Fact]
    public async Task PutAccount_WithStaleRowVersion_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var account = await PostAccountAsync(client);

        var response = await client.PutAsJsonAsync(
            $"/api/accounts/{account.Id}",
            new { Name = "Renamed", IsPostable = true, RowVersion = StaleToken });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains(AccountErrors.ConcurrencyCode, body);
    }

    [Fact]
    public async Task PatchAccountStatus_WithStaleRowVersion_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var account = await PostAccountAsync(client);

        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            $"/api/accounts/{account.Id}/status")
        {
            Content = JsonContent.Create(
                new { IsActive = false, RowVersion = StaleToken })
        };

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains(AccountErrors.ConcurrencyCode, body);
    }

    [Fact]
    public async Task PutAccount_WithCurrentRowVersion_ShouldReturnOk()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var account = await PostAccountAsync(client);

        var response = await client.PutAsJsonAsync(
            $"/api/accounts/{account.Id}",
            new { Name = "Renamed", IsPostable = true, account.RowVersion });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var updated = await response.Content.ReadFromJsonAsync<AccountResponse>();

        Assert.NotNull(updated);
        Assert.Equal("Renamed", updated.Name);
    }

    [Fact]
    public async Task PutAccountingPeriod_WithStaleRowVersion_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var createResponse = await client.PostAsJsonAsync(
            "/api/accounting-periods",
            new
            {
                Name = "January",
                StartDate = new DateOnly(2026, 1, 1),
                EndDate = new DateOnly(2026, 1, 31)
            });

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var period = await createResponse.Content
            .ReadFromJsonAsync<AccountingPeriodResponse>();

        Assert.NotNull(period);

        var response = await client.PutAsJsonAsync(
            $"/api/accounting-periods/{period.Id}",
            new
            {
                Name = "Renamed",
                StartDate = new DateOnly(2026, 1, 1),
                EndDate = new DateOnly(2026, 1, 31),
                RowVersion = StaleToken
            });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains(AccountingPeriodErrors.ConcurrencyCode, body);
    }

    // ---------- Helpers ----------

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new StoreXDbContext(options);
    }

    private static AccountingPeriodService CreatePeriodService(
        StoreXDbContext context)
    {
        return new AccountingPeriodService(
            context,
            new FixedClock(new DateTime(2026, 2, 10, 12, 0, 0, DateTimeKind.Utc)),
            new FixedCurrentUser());
    }

    private static async Task<AccountResponse> CreateAccountAsync(
        AccountService service)
    {
        var result = await service.CreateAsync(new CreateAccountRequest(
            "CASH", "Cash", "Asset", true, null, null));

        Assert.True(result.IsSuccess, result.Error.Description);

        return result.Value!;
    }

    private static async Task<AccountingPeriodResponse> CreatePeriodAsync(
        AccountingPeriodService service)
    {
        var result = await service.CreateAsync(new CreateAccountingPeriodRequest(
            "January", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)));

        Assert.True(result.IsSuccess, result.Error.Description);

        return result.Value!;
    }

    private static async Task<AccountResponse> PostAccountAsync(
        HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/accounts",
            new
            {
                Code = "CASH",
                Name = "Cash",
                Type = "Asset",
                IsPostable = true,
                ParentId = (Guid?)null,
                SystemKey = (string?)null
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var account = await response.Content.ReadFromJsonAsync<AccountResponse>();

        Assert.NotNull(account);

        return account;
    }

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTime utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTime UtcNow { get; }
    }

    private sealed class FixedCurrentUser : ICurrentUser
    {
        public Guid? UserId => Guid.Parse("11111111-1111-1111-1111-111111111111");

        public Guid? BranchId => null;
    }
}
