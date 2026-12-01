using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Treasury.Application;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class PaymentPostingServiceTests
{
    private static readonly DateOnly PaymentDate = new(2026, 1, 15);

    // ---------- Confirm ----------

    [Fact]
    public async Task ConfirmAsync_ShouldMarkThePaymentConfirmedAndLinkTheEntry()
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
    public async Task ConfirmAsync_ShouldDebitTheSuppliersPayableAndCreditTheCashbox()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync(250m);

        await env.Service.ConfirmAsync(draft.Id);

        var entry = await env.Context.JournalEntries.SingleAsync();
        Assert.Equal("Payment", entry.SourceType);
        Assert.Equal(draft.Id, entry.SourceId);
        Assert.Equal(env.Branch.Id, entry.BranchId);
        Assert.Equal(PaymentDate, entry.EntryDate);

        var payables = await env.TotalsAsync(env.PayablesAccount.Id);
        Assert.Equal(250m, payables.Debit);
        Assert.Equal(0m, payables.Credit);

        var cash = await env.TotalsAsync(env.CashAccount.Id);
        Assert.Equal(0m, cash.Debit);
        Assert.Equal(250m, cash.Credit);

        var partyLine = await env.Context.JournalLines
            .SingleAsync(line => line.AccountId == env.PayablesAccount.Id);
        Assert.Equal((PartyType?)PartyType.Supplier, partyLine.PartyType);
        Assert.Equal(env.Supplier.Id, partyLine.PartyId);
    }

    [Fact]
    public async Task ConfirmAsync_WithBankAccount_ShouldCreditTheBankLedgerAccount()
    {
        using var env = new Env();
        var (bank, bankLedger) = await env.AddBankAsync();
        var draft = await env.CreateDraftAsync(
            100m, TreasuryAccountType.BankAccount, bank.Id);

        var result = await env.Service.ConfirmAsync(draft.Id);

        Assert.True(result.IsSuccess, result.Error.Description);

        var bankTotals = await env.TotalsAsync(bankLedger.Id);
        Assert.Equal(100m, bankTotals.Credit);

        var cash = await env.TotalsAsync(env.CashAccount.Id);
        Assert.Equal(0m, cash.Credit);
    }

    [Fact]
    public async Task ConfirmAsync_WhenMissing_ShouldReturnNotFound()
    {
        using var env = new Env();

        var result = await env.Service.ConfirmAsync(Guid.NewGuid());

        AssertFailure(result, TreasuryErrors.PaymentNotFoundCode);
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
    public async Task ConfirmAsync_WhenSupplierBecameInactive_ShouldFailAndStayDraft()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();
        env.Parties.SetState(PartyType.Supplier, env.Supplier.Id, false, false);

        var result = await env.Service.ConfirmAsync(draft.Id);

        AssertFailure(result, TreasuryErrors.PartyInactiveCode);
        await AssertStillDraftWithNoEntriesAsync(env, draft.Id);
    }

    [Fact]
    public async Task ConfirmAsync_WhenSupplierBecameArchived_ShouldFailAndStayDraft()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();
        env.Parties.SetState(PartyType.Supplier, env.Supplier.Id, true, true);

        var result = await env.Service.ConfirmAsync(draft.Id);

        AssertFailure(result, TreasuryErrors.PartyArchivedCode);
        await AssertStillDraftWithNoEntriesAsync(env, draft.Id);
    }

    [Fact]
    public async Task ConfirmAsync_WhenCashboxBecameInactive_ShouldFailAndStayDraft()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync();

        env.Cashbox.SetActive(false);
        await env.Context.SaveChangesAsync();

        var result = await env.Service.ConfirmAsync(draft.Id);

        AssertFailure(result, TreasuryErrors.TreasuryAccountInactiveCode);
        await AssertStillDraftWithNoEntriesAsync(env, draft.Id);
    }

    [Fact]
    public async Task ConfirmAsync_WithoutPayablesAccount_ShouldFailAndStayDraft()
    {
        using var env = new Env(withPayablesKey: false);
        var draft = await env.CreateDraftAsync();

        var result = await env.Service.ConfirmAsync(draft.Id);

        AssertFailure(result, TreasuryErrors.SystemAccountMissingCode);
        await AssertStillDraftWithNoEntriesAsync(env, draft.Id);
    }

    [Fact]
    public async Task ConfirmAsync_WhenPostingFails_ShouldPostNothingAndStayDraft()
    {
        // No accounting period covers the payment date, so the posting is refused.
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

        var result = await env.Service.ReverseAsync(draft.Id, "  Wrong supplier  ");

        Assert.True(result.IsSuccess, result.Error.Description);

        var reversed = result.Value!;
        Assert.Equal(DocumentStatus.Reversed, reversed.Status);
        Assert.Equal(confirmed.JournalEntryId, reversed.JournalEntryId);
        Assert.NotNull(reversed.ReversalJournalEntryId);
        Assert.Equal("Wrong supplier", reversed.ReversalReason);
        Assert.Equal(env.Clock.UtcNow, reversed.ReversedAtUtc);

        var reversalEntry = await env.Context.JournalEntries
            .SingleAsync(entry => entry.ReversalOfEntryId != null);

        Assert.Equal(reversalEntry.Id, reversed.ReversalJournalEntryId!.Value);
        Assert.Equal(confirmed.JournalEntryId!.Value, reversalEntry.ReversalOfEntryId!.Value);
    }

    [Fact]
    public async Task ReverseAsync_ShouldNetEveryAccountToZero()
    {
        using var env = new Env();
        var draft = await env.CreateDraftAsync(80m);
        await env.Service.ConfirmAsync(draft.Id);

        await env.Service.ReverseAsync(draft.Id, "Mistake");

        var cash = await env.TotalsAsync(env.CashAccount.Id);
        var payables = await env.TotalsAsync(env.PayablesAccount.Id);

        Assert.Equal(cash.Debit, cash.Credit);
        Assert.Equal(payables.Debit, payables.Credit);
        Assert.Equal(80m, cash.Credit);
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

        AssertFailure(result, TreasuryErrors.PaymentNotFoundCode);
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
        public Env(bool withPeriod = true, bool withPayablesKey = true)
        {
            var options = new DbContextOptionsBuilder<StoreXDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            Context = new StoreXDbContext(options);

            Branch = Branches.Add();
            Supplier = Parties.Add(PartyType.Supplier);

            CashAccount = new Account("1100", "Cash", AccountType.Asset, true);
            PayablesAccount = new Account("2100", "Payables", AccountType.Liability, true);
            Context.Accounts.AddRange(CashAccount, PayablesAccount);

            if (withPeriod)
            {
                Context.AccountingPeriods.Add(new AccountingPeriod(
                    "Year 2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
            }

            Cashbox = new Cashbox("CB-001", "Main cashbox", Branch.Id, CashAccount.Id);
            Context.Cashboxes.Add(Cashbox);

            Context.SaveChanges();

            if (withPayablesKey)
                SystemAccounts.Add(SystemAccountKeys.Payables, PayablesAccount.Id);

            Payments = new PaymentService(Context, Branches, Parties);
            Posting = new PostingService(Context, Clock, Branches);

            Service = new PaymentPostingService(
                Context, Branches, Parties, SystemAccounts, Posting, Payments, Clock);
        }

        public StoreXDbContext Context { get; }
        public TreasuryFakeClock Clock { get; } = new();
        public TreasuryFakeBranchLookup Branches { get; } = new();
        public TreasuryFakePartyLookup Parties { get; } = new();
        public TreasuryFakeSystemKeyLookup SystemAccounts { get; } = new();

        public BranchLookupResponse Branch { get; }
        public PartyLookupResponse Supplier { get; }
        public Account CashAccount { get; }
        public Account PayablesAccount { get; }
        public Cashbox Cashbox { get; }

        public PaymentService Payments { get; }
        public PostingService Posting { get; }
        public PaymentPostingService Service { get; }

        public async Task<(BankAccount Bank, Account Ledger)> AddBankAsync()
        {
            var ledger = new Account("1110", "Bank", AccountType.Asset, true);
            var bank = new BankAccount("BA-001", "Main bank", "Test Bank", "123456", ledger.Id);

            Context.Accounts.Add(ledger);
            Context.BankAccounts.Add(bank);
            await Context.SaveChangesAsync();

            return (bank, ledger);
        }

        public async Task<PaymentResponse> CreateDraftAsync(
            decimal amount = 100m,
            TreasuryAccountType type = TreasuryAccountType.Cashbox,
            Guid? treasuryAccountId = null)
        {
            var result = await Payments.CreateAsync(new CreatePaymentRequest(
                Branch.Id,
                PaymentDate,
                type,
                treasuryAccountId ?? Cashbox.Id,
                Supplier.Id,
                amount));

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

    private static async Task AssertStillDraftWithNoEntriesAsync(Env env, Guid paymentId)
    {
        var saved = await env.Payments.GetByIdAsync(paymentId);

        Assert.Equal(DocumentStatus.Draft, saved.Value!.Status);
        Assert.Null(saved.Value.JournalEntryId);
        Assert.Equal(0, await env.Context.JournalEntries.CountAsync());
    }

    private static async Task AssertStillConfirmedWithOneEntryAsync(Env env, Guid paymentId)
    {
        var saved = await env.Payments.GetByIdAsync(paymentId);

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
