using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

/// <summary>
/// Confirms and reverses cash transfers. The journal entry and the transfer change
/// are saved together by one SaveChanges, so either both happen or none.
/// </summary>
public sealed class CashTransferPostingService : ICashTransferPostingService
{
    public const string SourceType = "CashTransfer";

    private readonly StoreXDbContext _dbContext;
    private readonly IBranchLookup _branchLookup;
    private readonly IPostingService _postingService;
    private readonly ICashTransferService _transferService;
    private readonly IClock _clock;

    public CashTransferPostingService(
        StoreXDbContext dbContext,
        IBranchLookup branchLookup,
        IPostingService postingService,
        ICashTransferService transferService,
        IClock clock)
    {
        _dbContext = dbContext;
        _branchLookup = branchLookup;
        _postingService = postingService;
        _transferService = transferService;
        _clock = clock;
    }

    public async Task<Result<CashTransferResponse>> ConfirmAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var transfer = await _dbContext.CashTransfers
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (transfer is null)
            return Failure(TreasuryErrors.CashTransferNotFound);

        if (transfer.Status != DocumentStatus.Draft)
            return Failure(TreasuryErrors.DocumentNotDraft);

        var fromError = await TreasuryDocumentChecks.CheckTreasuryAccountAsync(
            _dbContext,
            TreasuryAccountType.Cashbox,
            transfer.FromCashboxId,
            null,
            cancellationToken);

        if (fromError is not null)
            return Failure(fromError);

        var toError = await TreasuryDocumentChecks.CheckTreasuryAccountAsync(
            _dbContext,
            TreasuryAccountType.Cashbox,
            transfer.ToCashboxId,
            null,
            cancellationToken);

        if (toError is not null)
            return Failure(toError);

        // The journal entry belongs to the branch of the source cashbox.
        var sourceBranchId = await _dbContext.Cashboxes
            .AsNoTracking()
            .Where(cashbox => cashbox.Id == transfer.FromCashboxId)
            .Select(cashbox => cashbox.BranchId)
            .FirstAsync(cancellationToken);

        var branchError = await TreasuryDocumentChecks.CheckBranchAsync(
            _branchLookup, sourceBranchId, cancellationToken);

        if (branchError is not null)
            return Failure(branchError);

        var fromLedgerId = await TreasuryDocumentChecks.GetLedgerAccountIdAsync(
            _dbContext,
            TreasuryAccountType.Cashbox,
            transfer.FromCashboxId,
            cancellationToken);

        var toLedgerId = await TreasuryDocumentChecks.GetLedgerAccountIdAsync(
            _dbContext,
            TreasuryAccountType.Cashbox,
            transfer.ToCashboxId,
            cancellationToken);

        if (fromLedgerId is null || toLedgerId is null)
            return Failure(TreasuryErrors.Validation("A cashbox was not found."));

        // Debit the receiving cashbox, credit the sending cashbox.
        var posted = await _postingService.PostAsync(
            new PostJournalEntryRequest(
                sourceBranchId,
                transfer.Date,
                SourceType,
                transfer.Id,
                $"Cash transfer {transfer.Number}",
                new List<PostJournalLineRequest>
                {
                    new(toLedgerId.Value, transfer.Amount, 0m),
                    new(fromLedgerId.Value, 0m, transfer.Amount)
                }),
            cancellationToken);

        // A failed posting adds nothing to the context, so the transfer stays a draft.
        if (posted.IsFailure)
            return Failure(posted.Error);

        try
        {
            transfer.Confirm(posted.Value, _clock.UtcNow);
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

        return await _transferService.GetByIdAsync(transfer.Id, cancellationToken);
    }

    public async Task<Result<CashTransferResponse>> ReverseAsync(
        Guid id,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var transfer = await _dbContext.CashTransfers
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (transfer is null)
            return Failure(TreasuryErrors.CashTransferNotFound);

        if (transfer.Status != DocumentStatus.Confirmed ||
            transfer.JournalEntryId is null)
            return Failure(TreasuryErrors.DocumentNotConfirmed);

        // Check the reason before posting anything.
        if (string.IsNullOrWhiteSpace(reason))
            return Failure(TreasuryErrors.Validation("A reversal reason is required."));

        var cleanReason = reason.Trim();

        if (cleanReason.Length > TreasuryDocument.ReversalReasonMaxLength)
            return Failure(TreasuryErrors.Validation(
                $"Reversal reason cannot exceed {TreasuryDocument.ReversalReasonMaxLength} characters."));

        var reversed = await _postingService.ReverseAsync(
            transfer.JournalEntryId.Value, cleanReason, cancellationToken);

        if (reversed.IsFailure)
            return Failure(reversed.Error);

        try
        {
            transfer.Reverse(reversed.Value, cleanReason, _clock.UtcNow);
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

        return await _transferService.GetByIdAsync(transfer.Id, cancellationToken);
    }

    private static Result<CashTransferResponse> Failure(Error error) =>
        Result<CashTransferResponse>.Failure(error);
}
