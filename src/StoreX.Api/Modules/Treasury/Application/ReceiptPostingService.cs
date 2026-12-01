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
/// Confirms and reverses receipts. The journal entry and the receipt change are
/// saved together by one SaveChanges, so either both happen or none.
/// </summary>
public sealed class ReceiptPostingService : IReceiptPostingService
{
    public const string SourceType = "Receipt";

    private readonly StoreXDbContext _dbContext;
    private readonly IBranchLookup _branchLookup;
    private readonly IPartyLookup _partyLookup;
    private readonly IAccountLookup _accountLookup;
    private readonly IPostingService _postingService;
    private readonly IReceiptService _receiptService;
    private readonly IClock _clock;

    public ReceiptPostingService(
        StoreXDbContext dbContext,
        IBranchLookup branchLookup,
        IPartyLookup partyLookup,
        IAccountLookup accountLookup,
        IPostingService postingService,
        IReceiptService receiptService,
        IClock clock)
    {
        _dbContext = dbContext;
        _branchLookup = branchLookup;
        _partyLookup = partyLookup;
        _accountLookup = accountLookup;
        _postingService = postingService;
        _receiptService = receiptService;
        _clock = clock;
    }

    public async Task<Result<ReceiptResponse>> ConfirmAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var receipt = await _dbContext.Receipts
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (receipt is null)
            return Failure(TreasuryErrors.ReceiptNotFound);

        if (receipt.Status != DocumentStatus.Draft)
            return Failure(TreasuryErrors.DocumentNotDraft);

        var branchError = await TreasuryDocumentChecks.CheckBranchAsync(
            _branchLookup, receipt.BranchId, cancellationToken);

        if (branchError is not null)
            return Failure(branchError);

        var partyError = await TreasuryDocumentChecks.CheckPartyAsync(
            _partyLookup, PartyType.Customer, receipt.CustomerId, cancellationToken);

        if (partyError is not null)
            return Failure(partyError);

        var treasuryError = await TreasuryDocumentChecks.CheckTreasuryAccountAsync(
            _dbContext,
            receipt.TreasuryAccountType,
            receipt.TreasuryAccountId,
            receipt.BranchId,
            cancellationToken);

        if (treasuryError is not null)
            return Failure(treasuryError);

        var ledgerAccountId = await TreasuryDocumentChecks.GetLedgerAccountIdAsync(
            _dbContext,
            receipt.TreasuryAccountType,
            receipt.TreasuryAccountId,
            cancellationToken);

        if (ledgerAccountId is null)
            return Failure(TreasuryErrors.Validation(
                "The cashbox or bank account was not found."));

        var receivables = await _accountLookup.FindBySystemKeyAsync(
            SystemAccountKeys.Receivables, cancellationToken);

        if (receivables is null)
            return Failure(TreasuryErrors.SystemAccountMissing);

        // Debit the cashbox or bank, credit the customer's receivable.
        var posted = await _postingService.PostAsync(
            new PostJournalEntryRequest(
                receipt.BranchId,
                receipt.Date,
                SourceType,
                receipt.Id,
                $"Receipt {receipt.Number}",
                new List<PostJournalLineRequest>
                {
                    new(ledgerAccountId.Value, receipt.Amount, 0m),
                    new(receivables.Id, 0m, receipt.Amount,
                        PartyType.Customer, receipt.CustomerId)
                }),
            cancellationToken);

        // A failed posting adds nothing to the context, so the receipt stays a draft.
        if (posted.IsFailure)
            return Failure(posted.Error);

        try
        {
            receipt.Confirm(posted.Value, _clock.UtcNow);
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

        return await _receiptService.GetByIdAsync(receipt.Id, cancellationToken);
    }

    public async Task<Result<ReceiptResponse>> ReverseAsync(
        Guid id,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var receipt = await _dbContext.Receipts
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (receipt is null)
            return Failure(TreasuryErrors.ReceiptNotFound);

        if (receipt.Status != DocumentStatus.Confirmed ||
            receipt.JournalEntryId is null)
            return Failure(TreasuryErrors.DocumentNotConfirmed);

        // Check the reason before posting anything.
        if (string.IsNullOrWhiteSpace(reason))
            return Failure(TreasuryErrors.Validation("A reversal reason is required."));

        var cleanReason = reason.Trim();

        if (cleanReason.Length > TreasuryDocument.ReversalReasonMaxLength)
            return Failure(TreasuryErrors.Validation(
                $"Reversal reason cannot exceed {TreasuryDocument.ReversalReasonMaxLength} characters."));

        var reversed = await _postingService.ReverseAsync(
            receipt.JournalEntryId.Value, cleanReason, cancellationToken);

        if (reversed.IsFailure)
            return Failure(reversed.Error);

        try
        {
            receipt.Reverse(reversed.Value, cleanReason, _clock.UtcNow);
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

        return await _receiptService.GetByIdAsync(receipt.Id, cancellationToken);
    }

    private static Result<ReceiptResponse> Failure(Error error) =>
        Result<ReceiptResponse>.Failure(error);
}
