using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Treasury.Application;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class CashTransferPostingServiceTests
{
    private static readonly DateOnly TransferDate = new(2026, 1, 15);

    // ---------- Confirm ----------

    [Fact]
    public async Task ConfirmAsync_ShouldMarkTheTransferConfirmedAndLinkTheEntry()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();

        var result = await env.Service.ConfirmAsync(draft.Id);

        Assert.True(result.IsSuccess, result.Error.Description);

        var confirmed = result.Value!;
        Assert.Equal(DocumentStatus.Confirmed, confirmed.Status);
        Assert.NotNull(confirmed.JournalEntryId);
        Assert.Equal(env.Clock.UtcNow, confirmed.ConfirmedAtUtc);

        var entry = await env.Context.JournalEntries.SingleAsync();
        Assert.Equal(entry.Id, confirmed.JournalEntryId!.Value);
    }

    [Fact]
    public async Task ConfirmAsync_ShouldDebitTheReceivingCashboxAndCreditTheSendingOne()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync(250m);

        await env.Service.ConfirmAsync(draft.Id);

        var entry = await env.Context.JournalEntries.SingleAsync();
        Assert.Equal("CashTransfer", entry.SourceType);
        Assert.Equal(draft.Id, entry.SourceId);
        Assert.Equal(env.BranchA.Id, entry.BranchId);
        Assert.Equal(TransferDate, entry.EntryDate);

        var from = await env.TotalsAsync(env.FromAccount.Id);
        Assert.Equal(0m, from.Debit);
        Assert.Equal(250m, from.Credit);

        var to = await env.TotalsAsync(env.ToAccount.Id);
        Assert.Equal(250m, to.Debit);
        Assert.Equal(0m, to.Credit);
    }

    [Fact]
    public async Task ConfirmAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = new Env();

        var result = await env.Service.ConfirmAsync(Guid.NewGuid());

        AssertFailure(result, TreasuryErrors.CashTransferNotFoundCode);
    }

    [Fact]
    public async Task ConfirmAsync_Twice_ShouldReturnNotDraftAndPostOnlyOnce()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();
        await env.Service.ConfirmAsync(draft.Id);

        var second = await env.Service.ConfirmAsync(draft.Id);

        AssertFailure(second, TreasuryErrors.DocumentNotDraftCode);
        Assert.Equal(1, await env.Context.JournalEntries.CountAsync());
    }

    [Fact]
    public async Task ConfirmAsync_WhenDestinationBecameInactive_ShouldFailAndStayDraft()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();

        env.ToCashbox.SetActive(false);
        await env.Context.SaveChangesAsync();

        var result = await env.Service.ConfirmAsync(draft.Id);

        AssertFailure(result, TreasuryErrors.TreasuryAccountInactiveCode);
        await AssertStillDraftWithNoEntriesAsync(env, draft.Id);
    }

    [Fact]
    public async Task ConfirmAsync_WhenSourceBecameInactive_ShouldFailAndStayDraft()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();

        env.FromCashbox.SetActive(false);
        await env.Context.SaveChangesAsync();

        var result = await env.Service.ConfirmAsync(draft.Id);

        AssertFailure(result, TreasuryErrors.TreasuryAccountInactiveCode);
        await AssertStillDraftWithNoEntriesAsync(env, draft.Id);
    }

    [Fact]
    public async Task ConfirmAsync_WhenPostingFails_ShouldPostNothingAndStayDraft()
    {
        // No accounting period covers the transfer date, so the posting is refused.
        using var env = new Env(withPeriod: false);
        var draft = await env.CreateDraftAsync();

        var result = await env.Service.ConfirmAsync(draft.Id);

        Assert.True(result.IsFailure);
        await AssertStillDraftWithNoEntriesAsync(env, draft.Id);
        Assert.Equal(0, await env.Context.JournalLines.CountAsync());
    }

    // ---------- Reverse ----------

    [Fact]
    public async Task ReverseAsync_ShouldMarkReversedAndLinkTheReversalEntry()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();
        var confirmed = (await env.Service.ConfirmAsync(draft.Id)).Value!;

        var result = await env.Service.ReverseAsync(draft.Id, "  Wrong amount  ");

        Assert.True(result.IsSuccess, result.Error.Description);

        var reversed = result.Value!;
        Assert.Equal(DocumentStatus.Reversed, reversed.Status);
        Assert.Equal(confirmed.JournalEntryId, reversed.JournalEntryId);
        Assert.NotNull(reversed.ReversalJournalEntryId);
        Assert.Equal("Wrong amount", reversed.ReversalReason);
        Assert.Equal(env.Clock.UtcNow, reversed.ReversedAtUtc);

        var reversalEntry = await env.Context.JournalEntries
            .SingleAsync(entry => entry.ReversalOfEntryId != null);

        Assert.Equal(reversalEntry.Id, reversed.ReversalJournalEntryId!.Value);
        Assert.Equal(confirmed.JournalEntryId!.Value, reversalEntry.ReversalOfEntryId!.Value);
    }

    [Fact]
    public async Task ReverseAsync_ShouldNetBothCashboxesToZero()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync(80m);
        await env.Service.ConfirmAsync(draft.Id);

        await env.Service.ReverseAsync(draft.Id, "Mistake");

        var from = await env.TotalsAsync(env.FromAccount.Id);
        var to = await env.TotalsAsync(env.ToAccount.Id);

        Assert.Equal(from.Debit, from.Credit);
        Assert.Equal(to.Debit, to.Credit);
        Assert.Equal(80m, to.Debit);
        Assert.Equal(2, await env.Context.JournalEntries.CountAsync());
    }

    [Fact]
    public async Task ReverseAsync_WhenDraft_ShouldReturnNotConfirmed()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();

        var result = await env.Service.ReverseAsync(draft.Id, "Reason");

        AssertFailure(result, TreasuryErrors.DocumentNotConfirmedCode);
    }

    [Fact]
    public async Task ReverseAsync_Twice_ShouldReturnNotConfirmedAndPostNoMore()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();
        await env.Service.ConfirmAsync(draft.Id);
        await env.Service.ReverseAsync(draft.Id, "Mistake");

        var again = await env.Service.ReverseAsync(draft.Id, "Again");

        AssertFailure(again, TreasuryErrors.DocumentNotConfirmedCode);
        Assert.Equal(2, await env.Context.JournalEntries.CountAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ReverseAsync_WithBlankReason_ShouldFailAndStayConfirmed(string reason)
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();
        await env.Service.ConfirmAsync(draft.Id);

        var result = await env.Service.ReverseAsync(draft.Id, reason);

        AssertFailure(result, TreasuryErrors.ValidationCode);
        await AssertStillConfirmedWithOneEntryAsync(env, draft.Id);
    }

    [Fact]
    public async Task ReverseAsync_WithTooLongReason_ShouldFailAndStayConfirmed()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();
        await env.Service.ConfirmAsync(draft.Id);

        var reason = new string('A', TreasuryDocument.ReversalReasonMaxLength + 1);

        var result = await env.Service.ReverseAsync(draft.Id, reason);

        AssertFailure(result, TreasuryErrors.ValidationCode);
        await AssertStillConfirmedWithOneEntryAsync(env, draft.Id);
    }

    [Fact]
    public async Task ReverseAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = new Env();

        var result = await env.Service.ReverseAsync(Guid.NewGuid(), "Reason");

        AssertFailure(result, TreasuryErrors.CashTransferNotFoundCode);
    }

    [Fact]
    public async Task ReverseAsync_WhenNoOpenPeriodAtReverseTime_ShouldStayConfirmed()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();
        await env.Service.ConfirmAsync(draft.Id);

        // The reversal is dated "today"; move today outside the only period.
        env.Clock.UtcNow = new DateTime(2027, 3, 1, 10, 0, 0, DateTimeKind.Utc);

        var result = await env.Service.ReverseAsync(draft.Id, "Mistake");

        Assert.True(result.IsFailure);
        await AssertStillConfirmedWithOneEntryAsync(env, draft.Id);
    }

    // ---------- Helpers ----------

    private sealed class Env : IDisposable
    {
        public Env(bool withPeriod = true)
        {
            var options = new DbContextOptionsBuilder<StoreXDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            Context = new StoreXDbContext(options);

            BranchA = Branches.Add();
            BranchB = Branches.Add();

            FromAccount = new Account("1100", "Cash A", AccountType.Asset, true);
            ToAccount = new Account("1101", "Cash B", AccountType.Asset, true);
            Context.Accounts.AddRange(FromAccount, ToAccount);

            if (withPeriod)
            {
                Context.AccountingPeriods.Add(new AccountingPeriod(
                    "Year 2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
            }

            FromCashbox = new Cashbox("CB-A", "Cashbox A", BranchA.Id, FromAccount.Id);
            ToCashbox = new Cashbox("CB-B", "Cashbox B", BranchB.Id, ToAccount.Id);
            Context.Cashboxes.AddRange(FromCashbox, ToCashbox);

            Context.SaveChanges();

            Transfers = new CashTransferService(Context, Branches);
            Posting = new PostingService(Context, Clock, Branches);

            Service = new CashTransferPostingService(
                Context, Branches, Posting, Transfers, Clock);
        }

        public StoreXDbContext Context { get; }
        public TreasuryFakeClock Clock { get; } = new();
        public TreasuryFakeBranchLookup Branches { get; } = new();

        public BranchLookupResponse BranchA { get; }
        public BranchLookupResponse BranchB { get; }
        public Account FromAccount { get; }
        public Account ToAccount { get; }
        public Cashbox FromCashbox { get; }
        public Cashbox ToCashbox { get; }

        public CashTransferService Transfers { get; }
        public PostingService Posting { get; }
        public CashTransferPostingService Service { get; }

        public async Task<CashTransferResponse> CreateDraftAsync(decimal amount = 100m)
        {
            var result = await Transfers.CreateAsync(new CreateCashTransferRequest(
                TransferDate, FromCashbox.Id, ToCashbox.Id, amount));

            Assert.True(result.IsSuccess, result.Error.Description);

            return result.Value!;
        }

        public async Task<(decimal Debit, decimal Credit)> TotalsAsync(Guid accountId)
        {
            var lines = await Context.JournalLines
                .Where(line => line.AccountId == accountId)
                .ToListAsync();

            return (lines.Sum(line => line.Debit), lines.Sum(line => line.Credit));
        }

        public void Dispose() => Context.Dispose();
    }

    private static async Task AssertStillDraftWithNoEntriesAsync(Env env, Guid transferId)
    {
        var saved = await env.Transfers.GetByIdAsync(transferId);

        Assert.Equal(DocumentStatus.Draft, saved.Value!.Status);
        Assert.Null(saved.Value.JournalEntryId);
        Assert.Equal(0, await env.Context.JournalEntries.CountAsync());
    }

    private static async Task AssertStillConfirmedWithOneEntryAsync(Env env, Guid transferId)
    {
        var saved = await env.Transfers.GetByIdAsync(transferId);

        Assert.Equal(DocumentStatus.Confirmed, saved.Value!.Status);
        Assert.Null(saved.Value.ReversalJournalEntryId);
        Assert.Equal(1, await env.Context.JournalEntries.CountAsync());
    }

    private static void AssertFailure<T>(Result<T> result, string code)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(code, result.Error.Code);
    }
}
