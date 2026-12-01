using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Treasury.Application;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class BankAccountServiceTests
{
    // ---------- Create ----------

    [Fact]
    public async Task CreateAsync_WithValidRequest_ShouldNormalizeAndSave()
    {
        using var env = NewEnv();
        var request = NewRequest(
            env, " ba-001 ", " Main Account ", " National Bank ", " 123456 ");

        var result = await env.Service.CreateAsync(request);

        Assert.True(result.IsSuccess);

        var account = result.Value!;
        Assert.NotEqual(Guid.Empty, account.Id);
        Assert.Equal("BA-001", account.Code);
        Assert.Equal("Main Account", account.Name);
        Assert.Equal("National Bank", account.BankName);
        Assert.Equal("123456", account.AccountNumber);
        Assert.Equal(request.AccountId, account.AccountId);
        Assert.True(account.IsActive);

        var saved = await env.Service.GetByIdAsync(account.Id);
        Assert.True(saved.IsSuccess);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateAsync_WithBlankCode_ShouldReturnValidationError(string code)
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(NewRequest(env, code));

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithBlankName_ShouldReturnValidationError()
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(
            NewRequest(env, "BA-001", name: "  "));

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithBlankBankName_ShouldReturnValidationError()
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(
            NewRequest(env, "BA-001", bankName: "  "));

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithBlankAccountNumber_ShouldReturnValidationError()
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(
            NewRequest(env, "BA-001", accountNumber: "  "));

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownAccount_ShouldReturnAccountNotFound()
    {
        using var env = NewEnv();
        var request = NewRequest(env, "BA-001") with { AccountId = Guid.NewGuid() };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.AccountNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveAccount_ShouldReturnAccountInactive()
    {
        using var env = NewEnv();
        var account = env.Accounts.Add(isActive: false);
        var request = NewRequest(env, "BA-001") with { AccountId = account.Id };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.AccountInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WithNotPostableAccount_ShouldReturnAccountNotPostable()
    {
        using var env = NewEnv();
        var account = env.Accounts.Add(isPostable: false);
        var request = NewRequest(env, "BA-001") with { AccountId = account.Id };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.AccountNotPostableCode);
    }

    [Fact]
    public async Task CreateAsync_WithDuplicateCode_ShouldReturnDuplicateError()
    {
        using var env = NewEnv();
        await CreateOkAsync(env, "BA-001");

        var result = await env.Service.CreateAsync(NewRequest(env, "ba-001"));

        AssertFailure(result, TreasuryErrors.BankAccountDuplicateCodeCode);
    }

    [Fact]
    public async Task CreateAsync_WhenAccountIsUsedByAnotherBankAccount_ShouldReturnError()
    {
        using var env = NewEnv();
        var first = await CreateOkAsync(env, "BA-001");

        var request = NewRequest(env, "BA-002") with { AccountId = first.AccountId };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.AccountInUseCode);
    }

    [Fact]
    public async Task CreateAsync_WhenAccountIsUsedByACashbox_ShouldReturnError()
    {
        using var env = NewEnv();
        var account = env.Accounts.Add();

        env.Context.Cashboxes.Add(
            new Cashbox("CB-001", "Main", Guid.NewGuid(), account.Id));
        await env.Context.SaveChangesAsync();

        var request = NewRequest(env, "BA-001") with { AccountId = account.Id };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.AccountInUseCode);
    }

    // ---------- GetById ----------

    [Fact]
    public async Task GetByIdAsync_WithExistingBankAccount_ShouldReturnIt()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env, "BA-001");

        var result = await env.Service.GetByIdAsync(created.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(created.Id, result.Value!.Id);
    }

    [Fact]
    public async Task GetByIdAsync_WithUnknownId_ShouldReturnNotFound()
    {
        using var env = NewEnv();

        var result = await env.Service.GetByIdAsync(Guid.NewGuid());

        AssertFailure(result, TreasuryErrors.BankAccountNotFoundCode);
    }

    // ---------- GetAll ----------

    [Fact]
    public async Task GetAllAsync_ShouldOrderByCode()
    {
        using var env = NewEnv();
        await CreateOkAsync(env, "BA-B");
        await CreateOkAsync(env, "BA-A");
        await CreateOkAsync(env, "BA-C");

        var page = await env.Service.GetAllAsync(new PagedRequest());

        Assert.Equal(
            new[] { "BA-A", "BA-B", "BA-C" },
            page.Items.Select(item => item.Code).ToArray());
    }

    [Fact]
    public async Task GetAllAsync_WithSearch_ShouldFilterByBankNameOrAccountNumber()
    {
        using var env = NewEnv();
        await CreateOkAsync(env, "BA-001", bankName: "National Bank", accountNumber: "111");
        await CreateOkAsync(env, "BA-002", bankName: "Delta Bank", accountNumber: "222");

        var byBank = await env.Service.GetAllAsync(
            new PagedRequest(), search: "Delta");

        var byNumber = await env.Service.GetAllAsync(
            new PagedRequest(), search: "111");

        Assert.Equal("BA-002", Assert.Single(byBank.Items).Code);
        Assert.Equal("BA-001", Assert.Single(byNumber.Items).Code);
    }

    [Fact]
    public async Task GetAllAsync_FilterByIsActive_ShouldFilter()
    {
        using var env = NewEnv();
        await CreateOkAsync(env, "BA-001");
        var inactive = await CreateOkAsync(env, "BA-002");
        await env.Service.ChangeStatusAsync(inactive.Id, false);

        var active = await env.Service.GetAllAsync(
            new PagedRequest(), isActive: true);

        var notActive = await env.Service.GetAllAsync(
            new PagedRequest(), isActive: false);

        Assert.Equal("BA-001", Assert.Single(active.Items).Code);
        Assert.Equal("BA-002", Assert.Single(notActive.Items).Code);
    }

    // ---------- Update ----------

    [Fact]
    public async Task UpdateAsync_ShouldChangeTheDetailsAndKeepTheCodeAndAccount()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env, "BA-001");

        var result = await env.Service.UpdateAsync(
            created.Id,
            new UpdateBankAccountRequest(" New Name ", " New Bank ", " 999 "));

        Assert.True(result.IsSuccess);
        Assert.Equal("New Name", result.Value!.Name);
        Assert.Equal("New Bank", result.Value.BankName);
        Assert.Equal("999", result.Value.AccountNumber);
        Assert.Equal("BA-001", result.Value.Code);
        Assert.Equal(created.AccountId, result.Value.AccountId);
    }

    [Fact]
    public async Task UpdateAsync_WithUnknownId_ShouldReturnNotFound()
    {
        using var env = NewEnv();

        var result = await env.Service.UpdateAsync(
            Guid.NewGuid(), new UpdateBankAccountRequest("Name", "Bank", "1"));

        AssertFailure(result, TreasuryErrors.BankAccountNotFoundCode);
    }

    [Fact]
    public async Task UpdateAsync_WithBlankValue_ShouldReturnValidationErrorAndChangeNothing()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env, "BA-001");

        var result = await env.Service.UpdateAsync(
            created.Id, new UpdateBankAccountRequest("Changed", "New Bank", "  "));

        AssertFailure(result, TreasuryErrors.ValidationCode);

        var saved = await env.Service.GetByIdAsync(created.Id);
        Assert.Equal("Main Account", saved.Value!.Name);
    }

    // ---------- ChangeStatus ----------

    [Fact]
    public async Task ChangeStatusAsync_ShouldDeactivateAndReactivate()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env, "BA-001");

        var off = await env.Service.ChangeStatusAsync(created.Id, false);
        Assert.False(off.Value!.IsActive);

        var on = await env.Service.ChangeStatusAsync(created.Id, true);
        Assert.True(on.Value!.IsActive);
    }

    [Fact]
    public async Task ChangeStatusAsync_WithUnknownId_ShouldReturnNotFound()
    {
        using var env = NewEnv();

        var result = await env.Service.ChangeStatusAsync(Guid.NewGuid(), false);

        AssertFailure(result, TreasuryErrors.BankAccountNotFoundCode);
    }

    // ---------- Helpers ----------

    private sealed class Env : IDisposable
    {
        public Env()
        {
            var options = new DbContextOptionsBuilder<StoreXDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            Context = new StoreXDbContext(options);
            Service = new BankAccountService(Context, Accounts);
        }

        public StoreXDbContext Context { get; }
        public TreasuryFakeAccountLookup Accounts { get; } = new();
        public BankAccountService Service { get; }

        public void Dispose() => Context.Dispose();
    }

    private static Env NewEnv() => new();

    // Each request gets its own new active account.
    private static CreateBankAccountRequest NewRequest(
        Env env,
        string code,
        string name = "Main Account",
        string bankName = "National Bank",
        string accountNumber = "123456")
    {
        return new CreateBankAccountRequest(
            code, name, bankName, accountNumber, env.Accounts.Add().Id);
    }

    private static async Task<BankAccountResponse> CreateOkAsync(
        Env env,
        string code,
        string name = "Main Account",
        string bankName = "National Bank",
        string accountNumber = "123456")
    {
        var result = await env.Service.CreateAsync(
            NewRequest(env, code, name, bankName, accountNumber));

        Assert.True(result.IsSuccess, result.Error.Description);

        return result.Value!;
    }

    private static void AssertFailure(Result<BankAccountResponse> result, string code)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(code, result.Error.Code);
    }
}
