using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Treasury.Application;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class CashboxServiceTests
{
    // ---------- Create ----------

    [Fact]
    public async Task CreateAsync_WithValidRequest_ShouldNormalizeAndSave()
    {
        using var env = NewEnv();
        var request = NewRequest(env, " cb-001 ", " Main Cashbox ");

        var result = await env.Service.CreateAsync(request);

        Assert.True(result.IsSuccess);

        var cashbox = result.Value!;
        Assert.NotEqual(Guid.Empty, cashbox.Id);
        Assert.Equal("CB-001", cashbox.Code);
        Assert.Equal("Main Cashbox", cashbox.Name);
        Assert.Equal(request.BranchId, cashbox.BranchId);
        Assert.Equal(request.AccountId, cashbox.AccountId);
        Assert.True(cashbox.IsActive);

        var saved = await env.Service.GetByIdAsync(cashbox.Id);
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
            NewRequest(env, "CB-001", "  "));

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyBranchId_ShouldReturnValidationError()
    {
        using var env = NewEnv();
        var request = NewRequest(env, "CB-001") with { BranchId = Guid.Empty };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownBranch_ShouldReturnBranchNotFound()
    {
        using var env = NewEnv();
        var request = NewRequest(env, "CB-001") with { BranchId = Guid.NewGuid() };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.BranchNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveBranch_ShouldReturnBranchInactive()
    {
        using var env = NewEnv();
        var branch = env.Branches.Add(isActive: false);
        var request = NewRequest(env, "CB-001") with { BranchId = branch.Id };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.BranchInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownAccount_ShouldReturnAccountNotFound()
    {
        using var env = NewEnv();
        var request = NewRequest(env, "CB-001") with { AccountId = Guid.NewGuid() };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.AccountNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveAccount_ShouldReturnAccountInactive()
    {
        using var env = NewEnv();
        var account = env.Accounts.Add(isActive: false);
        var request = NewRequest(env, "CB-001") with { AccountId = account.Id };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.AccountInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WithNotPostableAccount_ShouldReturnAccountNotPostable()
    {
        using var env = NewEnv();
        var account = env.Accounts.Add(isPostable: false);
        var request = NewRequest(env, "CB-001") with { AccountId = account.Id };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.AccountNotPostableCode);
    }

    [Fact]
    public async Task CreateAsync_WithDuplicateCode_ShouldReturnDuplicateError()
    {
        using var env = NewEnv();
        await CreateOkAsync(env, "CB-001");

        var result = await env.Service.CreateAsync(NewRequest(env, "cb-001"));

        AssertFailure(result, TreasuryErrors.CashboxDuplicateCodeCode);
    }

    [Fact]
    public async Task CreateAsync_WhenBranchAlreadyHasACashbox_ShouldReturnError()
    {
        using var env = NewEnv();
        var first = await CreateOkAsync(env, "CB-001");

        var request = NewRequest(env, "CB-002") with { BranchId = first.BranchId };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.BranchAlreadyHasCashboxCode);
    }

    [Fact]
    public async Task CreateAsync_WhenAccountIsUsedByAnotherCashbox_ShouldReturnError()
    {
        using var env = NewEnv();
        var first = await CreateOkAsync(env, "CB-001");

        var request = NewRequest(env, "CB-002") with { AccountId = first.AccountId };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.AccountInUseCode);
    }

    [Fact]
    public async Task CreateAsync_WhenAccountIsUsedByABankAccount_ShouldReturnError()
    {
        using var env = NewEnv();
        var account = env.Accounts.Add();

        env.Context.BankAccounts.Add(
            new BankAccount("BA-001", "Main", "Bank", "123", account.Id));
        await env.Context.SaveChangesAsync();

        var request = NewRequest(env, "CB-001") with { AccountId = account.Id };

        var result = await env.Service.CreateAsync(request);

        AssertFailure(result, TreasuryErrors.AccountInUseCode);
    }

    // ---------- GetById ----------

    [Fact]
    public async Task GetByIdAsync_WithExistingCashbox_ShouldReturnIt()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env, "CB-001");

        var result = await env.Service.GetByIdAsync(created.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(created.Id, result.Value!.Id);
    }

    [Fact]
    public async Task GetByIdAsync_WithUnknownId_ShouldReturnNotFound()
    {
        using var env = NewEnv();

        var result = await env.Service.GetByIdAsync(Guid.NewGuid());

        AssertFailure(result, TreasuryErrors.CashboxNotFoundCode);
    }

    // ---------- GetAll ----------

    [Fact]
    public async Task GetAllAsync_ShouldOrderByCode()
    {
        using var env = NewEnv();
        await CreateOkAsync(env, "CB-B");
        await CreateOkAsync(env, "CB-A");
        await CreateOkAsync(env, "CB-C");

        var page = await env.Service.GetAllAsync(new PagedRequest());

        Assert.Equal(
            new[] { "CB-A", "CB-B", "CB-C" },
            page.Items.Select(item => item.Code).ToArray());
    }

    [Fact]
    public async Task GetAllAsync_WithSearch_ShouldFilterByCodeOrName()
    {
        using var env = NewEnv();
        await CreateOkAsync(env, "CB-001", "Main Cashbox");
        await CreateOkAsync(env, "CB-002", "Cairo Cashbox");

        var byName = await env.Service.GetAllAsync(
            new PagedRequest(), search: "Cairo");

        var byCode = await env.Service.GetAllAsync(
            new PagedRequest(), search: "cb-001");

        Assert.Equal("CB-002", Assert.Single(byName.Items).Code);
        Assert.Equal("CB-001", Assert.Single(byCode.Items).Code);
    }

    [Fact]
    public async Task GetAllAsync_FilterByIsActive_ShouldFilter()
    {
        using var env = NewEnv();
        await CreateOkAsync(env, "CB-001");
        var inactive = await CreateOkAsync(env, "CB-002");
        await env.Service.ChangeStatusAsync(inactive.Id, false);

        var active = await env.Service.GetAllAsync(
            new PagedRequest(), isActive: true);

        var notActive = await env.Service.GetAllAsync(
            new PagedRequest(), isActive: false);

        Assert.Equal("CB-001", Assert.Single(active.Items).Code);
        Assert.Equal("CB-002", Assert.Single(notActive.Items).Code);
    }

    // ---------- Update ----------

    [Fact]
    public async Task UpdateAsync_ShouldChangeTheNameOnly()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env, "CB-001");

        var result = await env.Service.UpdateAsync(
            created.Id, new UpdateCashboxRequest(" New Name "));

        Assert.True(result.IsSuccess);
        Assert.Equal("New Name", result.Value!.Name);
        Assert.Equal("CB-001", result.Value.Code);
        Assert.Equal(created.BranchId, result.Value.BranchId);
        Assert.Equal(created.AccountId, result.Value.AccountId);
    }

    [Fact]
    public async Task UpdateAsync_WithUnknownId_ShouldReturnNotFound()
    {
        using var env = NewEnv();

        var result = await env.Service.UpdateAsync(
            Guid.NewGuid(), new UpdateCashboxRequest("Name"));

        AssertFailure(result, TreasuryErrors.CashboxNotFoundCode);
    }

    [Fact]
    public async Task UpdateAsync_WithBlankName_ShouldReturnValidationError()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env, "CB-001");

        var result = await env.Service.UpdateAsync(
            created.Id, new UpdateCashboxRequest("  "));

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    // ---------- ChangeStatus ----------

    [Fact]
    public async Task ChangeStatusAsync_ShouldDeactivateAndReactivate()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env, "CB-001");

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

        AssertFailure(result, TreasuryErrors.CashboxNotFoundCode);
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
            Service = new CashboxService(Context, Branches, Accounts);
        }

        public StoreXDbContext Context { get; }
        public TreasuryFakeBranchLookup Branches { get; } = new();
        public TreasuryFakeAccountLookup Accounts { get; } = new();
        public CashboxService Service { get; }

        public void Dispose() => Context.Dispose();
    }

    private static Env NewEnv() => new();

    // Each request gets its own new active branch and account.
    private static CreateCashboxRequest NewRequest(
        Env env,
        string code,
        string name = "Main Cashbox")
    {
        return new CreateCashboxRequest(
            code,
            name,
            env.Branches.Add().Id,
            env.Accounts.Add().Id);
    }

    private static async Task<CashboxResponse> CreateOkAsync(
        Env env,
        string code,
        string name = "Main Cashbox")
    {
        var result = await env.Service.CreateAsync(NewRequest(env, code, name));

        Assert.True(result.IsSuccess, result.Error.Description);

        return result.Value!;
    }

    private static void AssertFailure(Result<CashboxResponse> result, string code)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(code, result.Error.Code);
    }
}
