using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

/// <summary>
/// Confirms and reverses payments. The journal entry and the payment change are
/// saved together by one SaveChanges, so either both happen or none.
/// </summary>
public sealed class PaymentPostingService : IPaymentPostingService
{
    public const string SourceType = "Payment";

    private readonly StoreXDbContext _dbContext;
    private readonly IBranchLookup _branchLookup;
    private readonly IPartyLookup _partyLookup;
    private readonly IAccountLookup _accountLookup;
    private readonly IPostingService _postingService;
    private readonly IPaymentService _paymentService;
    private readonly IClock _clock;

    public PaymentPostingService(
        StoreXDbContext dbContext,
        IBranchLookup branchLookup,
        IPartyLookup partyLookup,
        IAccountLookup accountLookup,
        IPostingService postingService,
        IPaymentService paymentService,
        IClock clock)
    {
        _dbContext = dbContext;
        _branchLookup = branchLookup;
        _partyLookup = partyLookup;
        _accountLookup = accountLookup;
        _postingService = postingService;
        _paymentService = paymentService;
        _clock = clock;
    }

    public async Task<Result<PaymentResponse>> ConfirmAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var payment = await _dbContext.Payments
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (payment is null)
            return Failure(TreasuryErrors.PaymentNotFound);

        if (payment.Status != DocumentStatus.Draft)
            return Failure(TreasuryErrors.DocumentNotDraft);

        var branchError = await TreasuryDocumentChecks.CheckBranchAsync(
            _branchLookup, payment.BranchId, cancellationToken);

        if (branchError is not null)
            return Failure(branchError);

        var partyError = await TreasuryDocumentChecks.CheckPartyAsync(
            _partyLookup, PartyType.Supplier, payment.SupplierId, cancellationToken);

        if (partyError is not null)
            return Failure(partyError);

        var treasuryError = await TreasuryDocumentChecks.CheckTreasuryAccountAsync(
            _dbContext,
            payment.TreasuryAccountType,
            payment.TreasuryAccountId,
            payment.BranchId,
            cancellationToken);

        if (treasuryError is not null)
            return Failure(treasuryError);

        var ledgerAccountId = await TreasuryDocumentChecks.GetLedgerAccountIdAsync(
            _dbContext,
            payment.TreasuryAccountType,
            payment.TreasuryAccountId,
            cancellationToken);

        if (ledgerAccountId is null)
            return Failure(TreasuryErrors.Validation(
                "The cashbox or bank account was not found."));

        var payables = await _accountLookup.FindBySystemKeyAsync(
            SystemAccountKeys.Payables, cancellationToken);

        if (payables is null)
            return Failure(TreasuryErrors.SystemAccountMissing);

        // Debit the supplier's payable, credit the cashbox or bank.
        var posted = await _postingService.PostAsync(
            new PostJournalEntryRequest(
                payment.BranchId,
                payment.Date,
                SourceType,
                payment.Id,
                $"Payment {payment.Number}",
                new List<PostJournalLineRequest>
                {
                    new(payables.Id, payment.Amount, 0m,
                        PartyType.Supplier, payment.SupplierId),
                    new(ledgerAccountId.Value, 0m, payment.Amount)
                }),
            cancellationToken);

        // A failed posting adds nothing to the context, so the payment stays a draft.
        if (posted.IsFailure)
            return Failure(posted.Error);

        try
        {
            payment.Confirm(posted.Value, _clock.UtcNow);
        }
        catch (InvalidOperationException)
        {
            return Failure(TreasuryErrors.DocumentNotDraft);
        }

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure(TreasuryErrors.DocumentConcurrency);
        }

        return await _paymentService.GetByIdAsync(payment.Id, cancellationToken);
    }

    public async Task<Result<PaymentResponse>> ReverseAsync(
        Guid id,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var payment = await _dbContext.Payments
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (payment is null)
            return Failure(TreasuryErrors.PaymentNotFound);

        if (payment.Status != DocumentStatus.Confirmed ||
            payment.JournalEntryId is null)
            return Failure(TreasuryErrors.DocumentNotConfirmed);

        // Check the reason before posting anything.
        if (string.IsNullOrWhiteSpace(reason))
            return Failure(TreasuryErrors.Validation("A reversal reason is required."));

        var cleanReason = reason.Trim();

        if (cleanReason.Length > TreasuryDocument.ReversalReasonMaxLength)
            return Failure(TreasuryErrors.Validation(
                $"Reversal reason cannot exceed {TreasuryDocument.ReversalReasonMaxLength} characters."));

        var reversed = await _postingService.ReverseAsync(
            payment.JournalEntryId.Value, cleanReason, cancellationToken);

        if (reversed.IsFailure)
            return Failure(reversed.Error);

        try
        {
            payment.Reverse(reversed.Value, cleanReason, _clock.UtcNow);
        }
        catch (InvalidOperationException)
        {
            return Failure(TreasuryErrors.DocumentNotConfirmed);
        }

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure(TreasuryErrors.DocumentConcurrency);
        }

        return await _paymentService.GetByIdAsync(payment.Id, cancellationToken);
    }

    private static Result<PaymentResponse> Failure(Error error) =>
        Result<PaymentResponse>.Failure(error);
}
