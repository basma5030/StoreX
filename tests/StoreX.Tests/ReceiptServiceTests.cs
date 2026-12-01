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

public class ReceiptServiceTests
{
    private static readonly DateOnly Today = new(2026, 1, 15);

    // ---------- Create ----------

    [Fact]
    public async Task CreateAsync_WithValidRequest_ShouldSaveAsDraftWithFirstNumber()
    {
        using var env = NewEnv();
        var request = env.NewRequest() with { Description = "  January  " };

        var result = await env.Service.CreateAsync(request);

        Assert.True(result.IsSuccess);

        var receipt = result.Value!;
        Assert.NotEqual(Guid.Empty, receipt.Id);
        Assert.Equal("RCT-000001", receipt.Number);
        Assert.Equal(DocumentStatus.Draft, receipt.Status);
        Assert.Equal(env.Branch.Id, receipt.BranchId);
        Assert.Equal(env.Customer.Id, receipt.CustomerId);
        Assert.Equal(TreasuryAccountType.Cashbox, receipt.TreasuryAccountType);
        Assert.Equal(env.Cashbox.Id, receipt.TreasuryAccountId);
        Assert.Equal(100m, receipt.Amount);
        Assert.Equal("January", receipt.Description);
        Assert.Null(receipt.JournalEntryId);
    }

    [Fact]
    public async Task CreateAsync_Twice_ShouldGiveIncreasingNumbers()
    {
        using var env = NewEnv();

        var first = await env.Service.CreateAsync(env.NewRequest());
        var second = await env.Service.CreateAsync(env.NewRequest());

        Assert.Equal("RCT-000001", first.Value!.Number);
        Assert.Equal("RCT-000002", second.Value!.Number);
    }

    [Fact]
    public async Task CreateAsync_WithZeroAmount_ShouldReturnValidationError()
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { Amount = 0m });

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithMoreThanTwoDecimals_ShouldReturnValidationError()
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { Amount = 10.005m });

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithoutDate_ShouldReturnValidationError()
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { Date = DateOnly.MinValue });

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithEmptyCustomerId_ShouldReturnValidationError()
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { CustomerId = Guid.Empty });

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithUndefinedTreasuryAccountType_ShouldReturnValidationError()
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { TreasuryAccountType = (TreasuryAccountType)99 });

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownBranch_ShouldReturnBranchNotFound()
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { BranchId = Guid.NewGuid() });

        AssertFailure(result, TreasuryErrors.BranchNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveBranch_ShouldReturnBranchInactive()
    {
        using var env = NewEnv();
        var branch = env.Branches.Add(isActive: false);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { BranchId = branch.Id });

        AssertFailure(result, TreasuryErrors.BranchInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownCustomer_ShouldReturnPartyNotFound()
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { CustomerId = Guid.NewGuid() });

        AssertFailure(result, TreasuryErrors.PartyNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithSupplierIdAsCustomer_ShouldReturnPartyNotFound()
    {
        using var env = NewEnv();
        var supplier = env.Parties.Add(PartyType.Supplier);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { CustomerId = supplier.Id });

        AssertFailure(result, TreasuryErrors.PartyNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithArchivedCustomer_ShouldReturnPartyArchived()
    {
        using var env = NewEnv();
        var customer = env.Parties.Add(PartyType.Customer, isArchived: true);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { CustomerId = customer.Id });

        AssertFailure(result, TreasuryErrors.PartyArchivedCode);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveCustomer_ShouldReturnPartyInactive()
    {
        using var env = NewEnv();
        var customer = env.Parties.Add(PartyType.Customer, isActive: false);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { CustomerId = customer.Id });

        AssertFailure(result, TreasuryErrors.PartyInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownCashbox_ShouldReturnCashboxNotFound()
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { TreasuryAccountId = Guid.NewGuid() });

        AssertFailure(result, TreasuryErrors.CashboxNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveCashbox_ShouldReturnTreasuryAccountInactive()
    {
        using var env = NewEnv();
        var cashbox = await env.AddCashboxAsync(env.Branch.Id, isActive: false);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { TreasuryAccountId = cashbox.Id });

        AssertFailure(result, TreasuryErrors.TreasuryAccountInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WithCashboxOfAnotherBranch_ShouldReturnBranchMismatch()
    {
        using var env = NewEnv();
        var otherBranch = env.Branches.Add();
        var cashbox = await env.AddCashboxAsync(otherBranch.Id);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { TreasuryAccountId = cashbox.Id });

        AssertFailure(result, TreasuryErrors.CashboxBranchMismatchCode);
    }

    [Fact]
    public async Task CreateAsync_WithBankAccount_ShouldSucceed()
    {
        using var env = NewEnv();
        var bank = await env.AddBankAccountAsync();

        var result = await env.Service.CreateAsync(env.NewRequest() with
        {
            TreasuryAccountType = TreasuryAccountType.BankAccount,
            TreasuryAccountId = bank.Id
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(TreasuryAccountType.BankAccount, result.Value!.TreasuryAccountType);
        Assert.Equal(bank.Id, result.Value.TreasuryAccountId);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveBankAccount_ShouldReturnTreasuryAccountInactive()
    {
        using var env = NewEnv();
        var bank = await env.AddBankAccountAsync(isActive: false);

        var result = await env.Service.CreateAsync(env.NewRequest() with
        {
            TreasuryAccountType = TreasuryAccountType.BankAccount,
            TreasuryAccountId = bank.Id
        });

        AssertFailure(result, TreasuryErrors.TreasuryAccountInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownBankAccount_ShouldReturnBankAccountNotFound()
    {
        using var env = NewEnv();

        var result = await env.Service.CreateAsync(env.NewRequest() with
        {
            TreasuryAccountType = TreasuryAccountType.BankAccount,
            TreasuryAccountId = Guid.NewGuid()
        });

        AssertFailure(result, TreasuryErrors.BankAccountNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WhenAReferenceFails_ShouldSaveNothing()
    {
        using var env = NewEnv();

        await env.Service.CreateAsync(
            env.NewRequest() with { CustomerId = Guid.NewGuid() });

        var page = await env.Service.GetAllAsync(new PagedRequest());

        Assert.Equal(0, page.TotalCount);
    }

    // ---------- Get ----------

    [Fact]
    public async Task GetByIdAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = NewEnv();

        var result = await env.Service.GetByIdAsync(Guid.NewGuid());

        AssertFailure(result, TreasuryErrors.ReceiptNotFoundCode);
    }

    [Fact]
    public async Task GetByIdAsync_ShouldReturnTheSavedReceipt()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env);

        var result = await env.Service.GetByIdAsync(created.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(created.Number, result.Value!.Number);
        Assert.Equal(created.Amount, result.Value.Amount);
    }

    // ---------- List ----------

    [Fact]
    public async Task GetAllAsync_ShouldReturnNewestDateFirst()
    {
        using var env = NewEnv();
        await CreateOkAsync(env, date: new DateOnly(2026, 1, 10));
        await CreateOkAsync(env, date: new DateOnly(2026, 3, 10));
        await CreateOkAsync(env, date: new DateOnly(2026, 2, 10));

        var page = await env.Service.GetAllAsync(new PagedRequest());

        Assert.Equal(
            new[]
            {
                new DateOnly(2026, 3, 10),
                new DateOnly(2026, 2, 10),
                new DateOnly(2026, 1, 10)
            },
            page.Items.Select(item => item.Date).ToArray());
    }

    [Fact]
    public async Task GetAllAsync_ShouldFilterByStatus()
    {
        using var env = NewEnv();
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

    [Fact]
    public async Task GetAllAsync_ShouldFilterByCustomer()
    {
        using var env = NewEnv();
        var other = env.Parties.Add(PartyType.Customer);
        await CreateOkAsync(env);
        var forOther = await CreateOkAsync(env, customerId: other.Id);

        var page = await env.Service.GetAllAsync(
            new PagedRequest(), customerId: other.Id);

        Assert.Equal(forOther.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task GetAllAsync_ShouldFilterByDateRange()
    {
        using var env = NewEnv();
        await CreateOkAsync(env, date: new DateOnly(2026, 1, 5));
        var inside = await CreateOkAsync(env, date: new DateOnly(2026, 1, 20));
        await CreateOkAsync(env, date: new DateOnly(2026, 2, 25));

        var page = await env.Service.GetAllAsync(
            new PagedRequest(),
            fromDate: new DateOnly(2026, 1, 10),
            toDate: new DateOnly(2026, 2, 1));

        Assert.Equal(inside.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task GetAllAsync_ShouldSearchByNumber()
    {
        using var env = NewEnv();
        await CreateOkAsync(env);
        var second = await CreateOkAsync(env);

        var page = await env.Service.GetAllAsync(
            new PagedRequest(), search: " rct-000002 ");

        Assert.Equal(second.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task GetAllAsync_ShouldPage()
    {
        using var env = NewEnv();

        for (var day = 1; day <= 5; day++)
            await CreateOkAsync(env, date: new DateOnly(2026, 1, day));

        var page = await env.Service.GetAllAsync(
            new PagedRequest { PageNumber = 2, PageSize = 2 });

        Assert.Equal(5, page.TotalCount);
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(
            new[] { new DateOnly(2026, 1, 3), new DateOnly(2026, 1, 2) },
            page.Items.Select(item => item.Date).ToArray());
    }

    // ---------- Update ----------

    [Fact]
    public async Task UpdateAsync_ShouldChangeFieldsAndKeepNumberAndBranch()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env);
        var otherCustomer = env.Parties.Add(PartyType.Customer);
        var bank = await env.AddBankAccountAsync();

        var result = await env.Service.UpdateAsync(
            created.Id,
            new UpdateReceiptRequest(
                new DateOnly(2026, 2, 1),
                TreasuryAccountType.BankAccount,
                bank.Id,
                otherCustomer.Id,
                75.25m,
                "Changed"));

        Assert.True(result.IsSuccess);

        var updated = result.Value!;
        Assert.Equal(created.Number, updated.Number);
        Assert.Equal(created.BranchId, updated.BranchId);
        Assert.Equal(new DateOnly(2026, 2, 1), updated.Date);
        Assert.Equal(TreasuryAccountType.BankAccount, updated.TreasuryAccountType);
        Assert.Equal(bank.Id, updated.TreasuryAccountId);
        Assert.Equal(otherCustomer.Id, updated.CustomerId);
        Assert.Equal(75.25m, updated.Amount);
        Assert.Equal("Changed", updated.Description);
    }

    [Fact]
    public async Task UpdateAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = NewEnv();

        var result = await env.Service.UpdateAsync(
            Guid.NewGuid(), env.NewUpdate());

        AssertFailure(result, TreasuryErrors.ReceiptNotFoundCode);
    }

    [Fact]
    public async Task UpdateAsync_WhenConfirmed_ShouldReturnNotDraft()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env);
        await env.ConfirmAsync(created.Id);

        var result = await env.Service.UpdateAsync(created.Id, env.NewUpdate());

        AssertFailure(result, TreasuryErrors.DocumentNotDraftCode);
    }

    [Fact]
    public async Task UpdateAsync_WithInvalidAmount_ShouldKeepTheOldValues()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env);

        var result = await env.Service.UpdateAsync(
            created.Id, env.NewUpdate() with { Amount = -5m, Description = "New" });

        AssertFailure(result, TreasuryErrors.ValidationCode);

        var saved = await env.Service.GetByIdAsync(created.Id);
        Assert.Equal(100m, saved.Value!.Amount);
        Assert.Null(saved.Value.Description);
    }

    [Fact]
    public async Task UpdateAsync_WithUnknownCustomer_ShouldKeepTheOldValues()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env);

        var result = await env.Service.UpdateAsync(
            created.Id,
            env.NewUpdate() with { CustomerId = Guid.NewGuid(), Amount = 999m });

        AssertFailure(result, TreasuryErrors.PartyNotFoundCode);

        var saved = await env.Service.GetByIdAsync(created.Id);
        Assert.Equal(100m, saved.Value!.Amount);
        Assert.Equal(env.Customer.Id, saved.Value.CustomerId);
    }

    [Fact]
    public async Task UpdateAsync_WithCashboxOfAnotherBranch_ShouldReturnBranchMismatch()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env);
        var otherBranch = env.Branches.Add();
        var cashbox = await env.AddCashboxAsync(otherBranch.Id);

        var result = await env.Service.UpdateAsync(
            created.Id, env.NewUpdate() with { TreasuryAccountId = cashbox.Id });

        AssertFailure(result, TreasuryErrors.CashboxBranchMismatchCode);
    }

    // ---------- Delete ----------

    [Fact]
    public async Task DeleteAsync_ShouldRemoveTheDraft()
    {
        using var env = NewEnv();
        var created = await CreateOkAsync(env);

        var result = await env.Service.DeleteAsync(created.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(created.Id, result.Value);

        var saved = await env.Service.GetByIdAsync(created.Id);
        AssertFailure(saved, TreasuryErrors.ReceiptNotFoundCode);
    }

    [Fact]
    public async Task DeleteAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = NewEnv();

        var result = await env.Service.DeleteAsync(Guid.NewGuid());

        AssertFailure(result, TreasuryErrors.ReceiptNotFoundCode);
    }

    [Fact]
    public async Task DeleteAsync_WhenConfirmed_ShouldReturnNotDraftAndKeepIt()
    {
        using var env = NewEnv();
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
            Service = new ReceiptService(Context, Branches, Parties);

            Branch = Branches.Add();
            Customer = Parties.Add(PartyType.Customer);

            Cashbox = AddCashboxAsync(Branch.Id).GetAwaiter().GetResult();
        }

        public StoreXDbContext Context { get; }
        public TreasuryFakeBranchLookup Branches { get; } = new();
        public TreasuryFakePartyLookup Parties { get; } = new();
        public ReceiptService Service { get; }

        // An active branch, a customer and a cashbox of that branch.
        public BranchLookupResponse Branch { get; }
        public PartyLookupResponse Customer { get; }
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

        public async Task<BankAccount> AddBankAccountAsync(bool isActive = true)
        {
            var bank = new BankAccount(
                "BA-" + Guid.NewGuid().ToString("N")[..6],
                "Bank",
                "Test Bank",
                "123456",
                Guid.NewGuid());

            bank.SetActive(isActive);

            Context.BankAccounts.Add(bank);
            await Context.SaveChangesAsync();

            return bank;
        }

        public async Task ConfirmAsync(Guid receiptId)
        {
            var receipt = await Context.Receipts.SingleAsync(r => r.Id == receiptId);

            receipt.Confirm(Guid.NewGuid(), DateTime.UtcNow);
            await Context.SaveChangesAsync();
        }

        public CreateReceiptRequest NewRequest()
        {
            return new CreateReceiptRequest(
                Branch.Id,
                Today,
                TreasuryAccountType.Cashbox,
                Cashbox.Id,
                Customer.Id,
                100m);
        }

        public UpdateReceiptRequest NewUpdate()
        {
            return new UpdateReceiptRequest(
                Today,
                TreasuryAccountType.Cashbox,
                Cashbox.Id,
                Customer.Id,
                100m);
        }

        public void Dispose() => Context.Dispose();
    }

    private static Env NewEnv() => new();

    private static async Task<ReceiptResponse> CreateOkAsync(
        Env env,
        DateOnly? date = null,
        Guid? customerId = null)
    {
        var request = env.NewRequest() with
        {
            Date = date ?? Today,
            CustomerId = customerId ?? env.Customer.Id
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
