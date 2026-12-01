using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Treasury.Application;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class PaymentServiceTests
{
    private static readonly DateOnly Today = new(2026, 1, 15);

    // ---------- Create ----------

    [Fact]
    public async Task CreateAsync_WithValidRequest_ShouldSaveAsDraftWithFirstNumber()
    {
        using var env = new Env();
        var request = env.NewRequest() with { Description = "  Invoice 12  " };

        var result = await env.Service.CreateAsync(request);

        Assert.True(result.IsSuccess, result.Error.Description);

        var payment = result.Value!;
        Assert.Equal("PAY-000001", payment.Number);
        Assert.Equal(DocumentStatus.Draft, payment.Status);
        Assert.Equal(env.Branch.Id, payment.BranchId);
        Assert.Equal(env.Supplier.Id, payment.SupplierId);
        Assert.Equal(env.Cashbox.Id, payment.TreasuryAccountId);
        Assert.Equal(100m, payment.Amount);
        Assert.Equal("Invoice 12", payment.Description);
    }

    [Fact]
    public async Task CreateAsync_Twice_ShouldGiveIncreasingNumbers()
    {
        using var env = new Env();

        var first = await env.Service.CreateAsync(env.NewRequest());
        var second = await env.Service.CreateAsync(env.NewRequest());

        Assert.Equal("PAY-000001", first.Value!.Number);
        Assert.Equal("PAY-000002", second.Value!.Number);
    }

    [Fact]
    public async Task CreateAsync_WithZeroAmount_ShouldReturnValidationError()
    {
        using var env = new Env();

        var result = await env.Service.CreateAsync(env.NewRequest() with { Amount = 0m });

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownBranch_ShouldReturnBranchNotFound()
    {
        using var env = new Env();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { BranchId = Guid.NewGuid() });

        AssertFailure(result, TreasuryErrors.BranchNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveBranch_ShouldReturnBranchInactive()
    {
        using var env = new Env();
        var branch = env.Branches.Add(isActive: false);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { BranchId = branch.Id });

        AssertFailure(result, TreasuryErrors.BranchInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownSupplier_ShouldReturnPartyNotFound()
    {
        using var env = new Env();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { SupplierId = Guid.NewGuid() });

        AssertFailure(result, TreasuryErrors.PartyNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithCustomerIdAsSupplier_ShouldReturnPartyNotFound()
    {
        using var env = new Env();
        var customer = env.Parties.Add(PartyType.Customer);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { SupplierId = customer.Id });

        AssertFailure(result, TreasuryErrors.PartyNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithArchivedSupplier_ShouldReturnPartyArchived()
    {
        using var env = new Env();
        var supplier = env.Parties.Add(PartyType.Supplier, isArchived: true);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { SupplierId = supplier.Id });

        AssertFailure(result, TreasuryErrors.PartyArchivedCode);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveSupplier_ShouldReturnPartyInactive()
    {
        using var env = new Env();
        var supplier = env.Parties.Add(PartyType.Supplier, isActive: false);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { SupplierId = supplier.Id });

        AssertFailure(result, TreasuryErrors.PartyInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownCashbox_ShouldReturnCashboxNotFound()
    {
        using var env = new Env();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { TreasuryAccountId = Guid.NewGuid() });

        AssertFailure(result, TreasuryErrors.CashboxNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveCashbox_ShouldReturnTreasuryAccountInactive()
    {
        using var env = new Env();
        var cashbox = await env.AddCashboxAsync(env.Branch.Id, isActive: false);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { TreasuryAccountId = cashbox.Id });

        AssertFailure(result, TreasuryErrors.TreasuryAccountInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WithCashboxOfAnotherBranch_ShouldReturnBranchMismatch()
    {
        using var env = new Env();
        var otherBranch = env.Branches.Add();
        var cashbox = await env.AddCashboxAsync(otherBranch.Id);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { TreasuryAccountId = cashbox.Id });

        AssertFailure(result, TreasuryErrors.CashboxBranchMismatchCode);
    }

    [Fact]
    public async Task CreateAsync_WithBankAccount_ShouldSucceed()
    {
        using var env = new Env();
        var bank = await env.AddBankAccountAsync();

        var result = await env.Service.CreateAsync(env.NewRequest() with
        {
            TreasuryAccountType = TreasuryAccountType.BankAccount,
            TreasuryAccountId = bank.Id
        });

        Assert.True(result.IsSuccess, result.Error.Description);
        Assert.Equal(TreasuryAccountType.BankAccount, result.Value!.TreasuryAccountType);
    }

    [Fact]
    public async Task CreateAsync_WhenAReferenceFails_ShouldSaveNothing()
    {
        using var env = new Env();

        await env.Service.CreateAsync(
            env.NewRequest() with { SupplierId = Guid.NewGuid() });

        var page = await env.Service.GetAllAsync(new PagedRequest());

        Assert.Equal(0, page.TotalCount);
    }

    // ---------- Get / List ----------

    [Fact]
    public async Task GetByIdAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = new Env();

        var result = await env.Service.GetByIdAsync(Guid.NewGuid());

        AssertFailure(result, TreasuryErrors.PaymentNotFoundCode);
    }

    [Fact]
    public async Task GetAllAsync_ShouldFilterBySupplier()
    {
        using var env = new Env();
        var other = env.Parties.Add(PartyType.Supplier);
        await CreateOkAsync(env);
        var forOther = await CreateOkAsync(env, supplierId: other.Id);

        var page = await env.Service.GetAllAsync(
            new PagedRequest(), supplierId: other.Id);

        Assert.Equal(forOther.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task GetAllAsync_ShouldFilterByStatus()
    {
        using var env = new Env();
        var confirmed = await CreateOkAsync(env);
        await CreateOkAsync(env);
        await env.ConfirmAsync(confirmed.Id);

        var drafts = await env.Service.GetAllAsync(
            new PagedRequest(), status: DocumentStatus.Draft);
        var confirmedPage = await env.Service.GetAllAsync(
            new PagedRequest(), status: DocumentStatus.Confirmed);

        Assert.Single(drafts.Items);
        Assert.Equal(confirmed.Id, Assert.Single(confirmedPage.Items).Id);
    }

    // ---------- Update ----------

    [Fact]
    public async Task UpdateAsync_ShouldChangeFieldsAndKeepNumberAndBranch()
    {
        using var env = new Env();
        var created = await CreateOkAsync(env);
        var otherSupplier = env.Parties.Add(PartyType.Supplier);
        var bank = await env.AddBankAccountAsync();

        var result = await env.Service.UpdateAsync(
            created.Id,
            new UpdatePaymentRequest(
                new DateOnly(2026, 2, 1),
                TreasuryAccountType.BankAccount,
                bank.Id,
                otherSupplier.Id,
                75.25m,
                "Changed"));

        Assert.True(result.IsSuccess, result.Error.Description);

        var updated = result.Value!;
        Assert.Equal(created.Number, updated.Number);
        Assert.Equal(created.BranchId, updated.BranchId);
        Assert.Equal(otherSupplier.Id, updated.SupplierId);
        Assert.Equal(TreasuryAccountType.BankAccount, updated.TreasuryAccountType);
        Assert.Equal(75.25m, updated.Amount);
        Assert.Equal("Changed", updated.Description);
    }

    [Fact]
    public async Task UpdateAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = new Env();

        var result = await env.Service.UpdateAsync(Guid.NewGuid(), env.NewUpdate());

        AssertFailure(result, TreasuryErrors.PaymentNotFoundCode);
    }

    [Fact]
    public async Task UpdateAsync_WhenConfirmed_ShouldReturnNotDraft()
    {
        using var env = new Env();
        var created = await CreateOkAsync(env);
        await env.ConfirmAsync(created.Id);

        var result = await env.Service.UpdateAsync(created.Id, env.NewUpdate());

        AssertFailure(result, TreasuryErrors.DocumentNotDraftCode);
    }

    [Fact]
    public async Task UpdateAsync_WithInvalidAmount_ShouldKeepTheOldValues()
    {
        using var env = new Env();
        var created = await CreateOkAsync(env);

        var result = await env.Service.UpdateAsync(
            created.Id, env.NewUpdate() with { Amount = -5m, Description = "New" });

        AssertFailure(result, TreasuryErrors.ValidationCode);

        var saved = await env.Service.GetByIdAsync(created.Id);
        Assert.Equal(100m, saved.Value!.Amount);
        Assert.Null(saved.Value.Description);
    }

    // ---------- Delete ----------

    [Fact]
    public async Task DeleteAsync_ShouldRemoveTheDraft()
    {
        using var env = new Env();
        var created = await CreateOkAsync(env);

        var result = await env.Service.DeleteAsync(created.Id);

        Assert.True(result.IsSuccess);

        var saved = await env.Service.GetByIdAsync(created.Id);
        AssertFailure(saved, TreasuryErrors.PaymentNotFoundCode);
    }

    [Fact]
    public async Task DeleteAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = new Env();

        var result = await env.Service.DeleteAsync(Guid.NewGuid());

        AssertFailure(result, TreasuryErrors.PaymentNotFoundCode);
    }

    [Fact]
    public async Task DeleteAsync_WhenConfirmed_ShouldReturnNotDraftAndKeepIt()
    {
        using var env = new Env();
        var created = await CreateOkAsync(env);
        await env.ConfirmAsync(created.Id);

        var result = await env.Service.DeleteAsync(created.Id);

        AssertFailure(result, TreasuryErrors.DocumentNotDraftCode);

        var saved = await env.Service.GetByIdAsync(created.Id);
        Assert.True(saved.IsSuccess);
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
            Service = new PaymentService(Context, Branches, Parties);

            Branch = Branches.Add();
            Supplier = Parties.Add(PartyType.Supplier);

            Cashbox = AddCashboxAsync(Branch.Id).GetAwaiter().GetResult();
        }

        public StoreXDbContext Context { get; }
        public TreasuryFakeBranchLookup Branches { get; } = new();
        public TreasuryFakePartyLookup Parties { get; } = new();
        public PaymentService Service { get; }

        public BranchLookupResponse Branch { get; }
        public PartyLookupResponse Supplier { get; }
        public Cashbox Cashbox { get; }

        public async Task<Cashbox> AddCashboxAsync(Guid branchId, bool isActive = true)
        {
            var cashbox = new Cashbox(
                "CB-" + Guid.NewGuid().ToString("N")[..6],
                "Cashbox",
                branchId,
                Guid.NewGuid());

            cashbox.SetActive(isActive);

            Context.Cashboxes.Add(cashbox);
            await Context.SaveChangesAsync();

            return cashbox;
        }

        public async Task<BankAccount> AddBankAccountAsync()
        {
            var bank = new BankAccount(
                "BA-" + Guid.NewGuid().ToString("N")[..6],
                "Bank",
                "Test Bank",
                "123456",
                Guid.NewGuid());

            Context.BankAccounts.Add(bank);
            await Context.SaveChangesAsync();

            return bank;
        }

        public async Task ConfirmAsync(Guid paymentId)
        {
            var payment = await Context.Payments.SingleAsync(p => p.Id == paymentId);

            payment.Confirm(Guid.NewGuid(), DateTime.UtcNow);
            await Context.SaveChangesAsync();
        }

        public CreatePaymentRequest NewRequest()
        {
            return new CreatePaymentRequest(
                Branch.Id,
                Today,
                TreasuryAccountType.Cashbox,
                Cashbox.Id,
                Supplier.Id,
                100m);
        }

        public UpdatePaymentRequest NewUpdate()
        {
            return new UpdatePaymentRequest(
                Today,
                TreasuryAccountType.Cashbox,
                Cashbox.Id,
                Supplier.Id,
                100m);
        }

        public void Dispose() => Context.Dispose();
    }

    private static async Task<PaymentResponse> CreateOkAsync(
        Env env,
        Guid? supplierId = null)
    {
        var request = env.NewRequest() with
        {
            SupplierId = supplierId ?? env.Supplier.Id
        };

        var result = await env.Service.CreateAsync(request);

        Assert.True(result.IsSuccess, result.Error.Description);

        return result.Value!;
    }

    private static void AssertFailure<T>(Result<T> result, string code)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(code, result.Error.Code);
    }
}
