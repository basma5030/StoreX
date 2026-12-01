using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Treasury.Application;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class CashTransferServiceTests
{
    private static readonly DateOnly Today = new(2026, 1, 15);

    // ---------- Create ----------

    [Fact]
    public async Task CreateAsync_WithValidRequest_ShouldSaveAsDraftWithFirstNumber()
    {
        using var env = new Env();
        var request = env.NewRequest() with { Description = "  Daily cash  " };

        var result = await env.Service.CreateAsync(request);

        Assert.True(result.IsSuccess, result.Error.Description);

        var transfer = result.Value!;
        Assert.Equal("TRF-000001", transfer.Number);
        Assert.Equal(DocumentStatus.Draft, transfer.Status);
        Assert.Equal(env.From.Id, transfer.FromCashboxId);
        Assert.Equal(env.To.Id, transfer.ToCashboxId);
        Assert.Equal(100m, transfer.Amount);
        Assert.Equal("Daily cash", transfer.Description);
    }

    [Fact]
    public async Task CreateAsync_Twice_ShouldGiveIncreasingNumbers()
    {
        using var env = new Env();

        var first = await env.Service.CreateAsync(env.NewRequest());
        var second = await env.Service.CreateAsync(env.NewRequest());

        Assert.Equal("TRF-000001", first.Value!.Number);
        Assert.Equal("TRF-000002", second.Value!.Number);
    }

    [Fact]
    public async Task CreateAsync_WithZeroAmount_ShouldReturnValidationError()
    {
        using var env = new Env();

        var result = await env.Service.CreateAsync(env.NewRequest() with { Amount = 0m });

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_BetweenTheSameCashbox_ShouldReturnValidationError()
    {
        using var env = new Env();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { ToCashboxId = env.From.Id });

        AssertFailure(result, TreasuryErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownSourceCashbox_ShouldReturnCashboxNotFound()
    {
        using var env = new Env();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { FromCashboxId = Guid.NewGuid() });

        AssertFailure(result, TreasuryErrors.CashboxNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownDestinationCashbox_ShouldReturnCashboxNotFound()
    {
        using var env = new Env();

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { ToCashboxId = Guid.NewGuid() });

        AssertFailure(result, TreasuryErrors.CashboxNotFoundCode);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveSourceCashbox_ShouldReturnTreasuryAccountInactive()
    {
        using var env = new Env();
        var inactive = await env.AddCashboxAsync(env.BranchA.Id, isActive: false);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { FromCashboxId = inactive.Id });

        AssertFailure(result, TreasuryErrors.TreasuryAccountInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveDestinationCashbox_ShouldReturnTreasuryAccountInactive()
    {
        using var env = new Env();
        var inactive = await env.AddCashboxAsync(env.BranchB.Id, isActive: false);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { ToCashboxId = inactive.Id });

        AssertFailure(result, TreasuryErrors.TreasuryAccountInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WhenSourceBranchIsInactive_ShouldReturnBranchInactive()
    {
        using var env = new Env();
        var inactiveBranch = env.Branches.Add(isActive: false);
        var source = await env.AddCashboxAsync(inactiveBranch.Id);

        var result = await env.Service.CreateAsync(
            env.NewRequest() with { FromCashboxId = source.Id });

        AssertFailure(result, TreasuryErrors.BranchInactiveCode);
    }

    [Fact]
    public async Task CreateAsync_WhenAReferenceFails_ShouldSaveNothing()
    {
        using var env = new Env();

        await env.Service.CreateAsync(
            env.NewRequest() with { ToCashboxId = Guid.NewGuid() });

        var page = await env.Service.GetAllAsync(new PagedRequest());

        Assert.Equal(0, page.TotalCount);
    }

    // ---------- Get / List ----------

    [Fact]
    public async Task GetByIdAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = new Env();

        var result = await env.Service.GetByIdAsync(Guid.NewGuid());

        AssertFailure(result, TreasuryErrors.CashTransferNotFoundCode);
    }

    [Fact]
    public async Task GetAllAsync_ShouldFilterBySourceCashbox()
    {
        using var env = new Env();
        var otherSource = await env.AddCashboxAsync(env.BranchA.Id);
        await CreateOkAsync(env);
        var forOther = await CreateOkAsync(env, fromCashboxId: otherSource.Id);

        var page = await env.Service.GetAllAsync(
            new PagedRequest(), fromCashboxId: otherSource.Id);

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
    public async Task UpdateAsync_ShouldChangeFieldsAndKeepTheNumber()
    {
        using var env = new Env();
        var created = await CreateOkAsync(env);
        var newTo = await env.AddCashboxAsync(env.BranchB.Id);

        var result = await env.Service.UpdateAsync(
            created.Id,
            new UpdateCashTransferRequest(
                new DateOnly(2026, 2, 1),
                env.From.Id,
                newTo.Id,
                75.25m,
                "Changed"));

        Assert.True(result.IsSuccess, result.Error.Description);

        var updated = result.Value!;
        Assert.Equal(created.Number, updated.Number);
        Assert.Equal(newTo.Id, updated.ToCashboxId);
        Assert.Equal(75.25m, updated.Amount);
        Assert.Equal("Changed", updated.Description);
    }

    [Fact]
    public async Task UpdateAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = new Env();

        var result = await env.Service.UpdateAsync(Guid.NewGuid(), env.NewUpdate());

        AssertFailure(result, TreasuryErrors.CashTransferNotFoundCode);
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

    [Fact]
    public async Task UpdateAsync_ToTheSameCashbox_ShouldFailAndKeepTheOldValues()
    {
        using var env = new Env();
        var created = await CreateOkAsync(env);

        var result = await env.Service.UpdateAsync(
            created.Id, env.NewUpdate() with { ToCashboxId = env.From.Id });

        AssertFailure(result, TreasuryErrors.ValidationCode);

        var saved = await env.Service.GetByIdAsync(created.Id);
        Assert.Equal(env.To.Id, saved.Value!.ToCashboxId);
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
        AssertFailure(saved, TreasuryErrors.CashTransferNotFoundCode);
    }

    [Fact]
    public async Task DeleteAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = new Env();

        var result = await env.Service.DeleteAsync(Guid.NewGuid());

        AssertFailure(result, TreasuryErrors.CashTransferNotFoundCode);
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
            Service = new CashTransferService(Context, Branches);

            BranchA = Branches.Add();
            BranchB = Branches.Add();

            From = AddCashboxAsync(BranchA.Id).GetAwaiter().GetResult();
            To = AddCashboxAsync(BranchB.Id).GetAwaiter().GetResult();
        }

        public StoreXDbContext Context { get; }
        public TreasuryFakeBranchLookup Branches { get; } = new();
        public CashTransferService Service { get; }

        public StoreX.Api.Modules.Organization.Contracts.BranchLookupResponse BranchA { get; }
        public StoreX.Api.Modules.Organization.Contracts.BranchLookupResponse BranchB { get; }
        public Cashbox From { get; }
        public Cashbox To { get; }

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

        public async Task ConfirmAsync(Guid transferId)
        {
            var transfer = await Context.CashTransfers.SingleAsync(t => t.Id == transferId);

            transfer.Confirm(Guid.NewGuid(), DateTime.UtcNow);
            await Context.SaveChangesAsync();
        }

        public CreateCashTransferRequest NewRequest()
        {
            return new CreateCashTransferRequest(Today, From.Id, To.Id, 100m);
        }

        public UpdateCashTransferRequest NewUpdate()
        {
            return new UpdateCashTransferRequest(Today, From.Id, To.Id, 100m);
        }

        public void Dispose() => Context.Dispose();
    }

    private static async Task<CashTransferResponse> CreateOkAsync(
        Env env,
        Guid? fromCashboxId = null)
    {
        var request = env.NewRequest() with
        {
            FromCashboxId = fromCashboxId ?? env.From.Id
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
