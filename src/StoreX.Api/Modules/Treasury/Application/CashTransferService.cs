using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public sealed class CashTransferService : ICashTransferService
{
    private const string NumberPrefix = "TRF-";
    private const int MaxNumberAttempts = 3;

    private readonly StoreXDbContext _dbContext;
    private readonly IBranchLookup _branchLookup;

    public CashTransferService(
        StoreXDbContext dbContext,
        IBranchLookup branchLookup)
    {
        _dbContext = dbContext;
        _branchLookup = branchLookup;
    }

    public async Task<Result<CashTransferResponse>> CreateAsync(
        CreateCashTransferRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Validate the fields first with a placeholder number.
        try
        {
            _ = NewTransfer(NumberPrefix + "000000", request);
        }
        catch (ArgumentException exception)
        {
            return Failure(TreasuryErrors.Validation(
                TreasuryHelpers.CleanMessage(exception)));
        }

        var referenceError = await CheckReferencesAsync(
            request.FromCashboxId, request.ToCashboxId, cancellationToken);

        if (referenceError is not null)
            return Failure(referenceError);

        for (var attempt = 1; attempt <= MaxNumberAttempts; attempt++)
        {
            var lastNumber = await _dbContext.CashTransfers
                .AsNoTracking()
                .Where(existing => existing.Number.StartsWith(NumberPrefix))
                .OrderByDescending(existing => existing.Number.Length)
                .ThenByDescending(existing => existing.Number)
                .Select(existing => existing.Number)
                .FirstOrDefaultAsync(cancellationToken);

            var transfer = NewTransfer(
                TreasuryNumbering.Next(NumberPrefix, lastNumber), request);

            _dbContext.CashTransfers.Add(transfer);

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);

                return Result<CashTransferResponse>.Success(ToResponse(transfer));
            }
            catch (DbUpdateException)
            {
                // Most likely another request took the same number. Try again.
                _dbContext.Entry(transfer).State = EntityState.Detached;
            }
        }

        return Failure(TreasuryErrors.DocumentNumberConflict);
    }

    public async Task<PagedResult<CashTransferResponse>> GetAllAsync(
        PagedRequest request,
        string? search = null,
        DocumentStatus? status = null,
        Guid? fromCashboxId = null,
        Guid? toCashboxId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IQueryable<CashTransfer> query = _dbContext.CashTransfers.AsNoTracking();

        if (status.HasValue)
        {
            var wanted = status.Value;
            query = query.Where(transfer => transfer.Status == wanted);
        }

        if (fromCashboxId.HasValue)
        {
            var wanted = fromCashboxId.Value;
            query = query.Where(transfer => transfer.FromCashboxId == wanted);
        }

        if (toCashboxId.HasValue)
        {
            var wanted = toCashboxId.Value;
            query = query.Where(transfer => transfer.ToCashboxId == wanted);
        }

        if (fromDate.HasValue)
        {
            var from = fromDate.Value;
            query = query.Where(transfer => transfer.Date >= from);
        }

        if (toDate.HasValue)
        {
            var to = toDate.Value;
            query = query.Where(transfer => transfer.Date <= to);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(transfer => transfer.Number.Contains(term));
        }

        var ordered = query
            .OrderByDescending(transfer => transfer.Date)
            .ThenByDescending(transfer => transfer.Number);

        var totalCount = await ordered.CountAsync(cancellationToken);

        var transfers = await ordered
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<CashTransferResponse>(
            transfers.Select(ToResponse).ToList(),
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public async Task<Result<CashTransferResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var transfer = await _dbContext.CashTransfers
            .AsNoTracking()
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        return transfer is null
            ? Failure(TreasuryErrors.CashTransferNotFound)
            : Result<CashTransferResponse>.Success(ToResponse(transfer));
    }

    public async Task<Result<CashTransferResponse>> UpdateAsync(
        Guid id,
        UpdateCashTransferRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var transfer = await _dbContext.CashTransfers
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (transfer is null)
            return Failure(TreasuryErrors.CashTransferNotFound);

        if (transfer.Status != DocumentStatus.Draft)
            return Failure(TreasuryErrors.DocumentNotDraft);

        // Check the references before touching the entity, so a failure changes nothing.
        var referenceError = await CheckReferencesAsync(
            request.FromCashboxId, request.ToCashboxId, cancellationToken);

        if (referenceError is not null)
            return Failure(referenceError);

        try
        {
            transfer.UpdateDraft(
                request.Date,
                request.FromCashboxId,
                request.ToCashboxId,
                request.Amount,
                request.Description);
        }
        catch (ArgumentException exception)
        {
            return Failure(TreasuryErrors.Validation(
                TreasuryHelpers.CleanMessage(exception)));
        }
        catch (InvalidOperationException)
        {
            return Failure(TreasuryErrors.DocumentNotDraft);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<CashTransferResponse>.Success(ToResponse(transfer));
    }

    public async Task<Result<Guid>> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var transfer = await _dbContext.CashTransfers
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (transfer is null)
            return Result<Guid>.Failure(TreasuryErrors.CashTransferNotFound);

        if (transfer.Status != DocumentStatus.Draft)
            return Result<Guid>.Failure(TreasuryErrors.DocumentNotDraft);

        _dbContext.CashTransfers.Remove(transfer);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(id);
    }

    // Both cashboxes must exist and be active, and the source cashbox's branch must be active.
    private async Task<Error?> CheckReferencesAsync(
        Guid fromCashboxId,
        Guid toCashboxId,
        CancellationToken cancellationToken)
    {
        var fromError = await TreasuryDocumentChecks.CheckTreasuryAccountAsync(
            _dbContext,
            TreasuryAccountType.Cashbox,
            fromCashboxId,
            null,
            cancellationToken);

        if (fromError is not null)
            return fromError;

        var toError = await TreasuryDocumentChecks.CheckTreasuryAccountAsync(
            _dbContext,
            TreasuryAccountType.Cashbox,
            toCashboxId,
            null,
            cancellationToken);

        if (toError is not null)
            return toError;

        var sourceBranchId = await _dbContext.Cashboxes
            .AsNoTracking()
            .Where(cashbox => cashbox.Id == fromCashboxId)
            .Select(cashbox => cashbox.BranchId)
            .FirstAsync(cancellationToken);

        return await TreasuryDocumentChecks.CheckBranchAsync(
            _branchLookup, sourceBranchId, cancellationToken);
    }

    private static CashTransfer NewTransfer(
        string number,
        CreateCashTransferRequest request)
    {
        return new CashTransfer(
            number,
            request.Date,
            request.FromCashboxId,
            request.ToCashboxId,
            request.Amount,
            request.Description);
    }

    private static Result<CashTransferResponse> Failure(Error error) =>
        Result<CashTransferResponse>.Failure(error);

    private static CashTransferResponse ToResponse(CashTransfer transfer)
    {
        return new CashTransferResponse(
            transfer.Id,
            transfer.Number,
            transfer.Date,
            transfer.FromCashboxId,
            transfer.ToCashboxId,
            transfer.Amount,
            transfer.Description,
            transfer.Status,
            transfer.JournalEntryId,
            transfer.ConfirmedAtUtc,
            transfer.ReversalJournalEntryId,
            transfer.ReversedAtUtc,
            transfer.ReversalReason,
            transfer.CreatedAtUtc,
            transfer.UpdatedAtUtc);
    }
}
