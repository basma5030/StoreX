using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public sealed class ReceiptService : IReceiptService
{
    private const string NumberPrefix = "RCT-";
    private const int MaxNumberAttempts = 3;

    private readonly StoreXDbContext _dbContext;
    private readonly IBranchLookup _branchLookup;
    private readonly IPartyLookup _partyLookup;

    public ReceiptService(
        StoreXDbContext dbContext,
        IBranchLookup branchLookup,
        IPartyLookup partyLookup)
    {
        _dbContext = dbContext;
        _branchLookup = branchLookup;
        _partyLookup = partyLookup;
    }

    public async Task<Result<ReceiptResponse>> CreateAsync(
        CreateReceiptRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Validate the fields first with a placeholder number.
        try
        {
            _ = NewReceipt(NumberPrefix + "000000", request);
        }
        catch (ArgumentException exception)
        {
            return Failure(TreasuryErrors.Validation(
                TreasuryHelpers.CleanMessage(exception)));
        }

        var referenceError = await CheckReferencesAsync(
            request.BranchId,
            request.TreasuryAccountType,
            request.TreasuryAccountId,
            request.CustomerId,
            cancellationToken);

        if (referenceError is not null)
            return Failure(referenceError);

        for (var attempt = 1; attempt <= MaxNumberAttempts; attempt++)
        {
            var lastNumber = await _dbContext.Receipts
                .AsNoTracking()
                .Where(existing => existing.Number.StartsWith(NumberPrefix))
                .OrderByDescending(existing => existing.Number.Length)
                .ThenByDescending(existing => existing.Number)
                .Select(existing => existing.Number)
                .FirstOrDefaultAsync(cancellationToken);

            var receipt = NewReceipt(
                TreasuryNumbering.Next(NumberPrefix, lastNumber), request);

            _dbContext.Receipts.Add(receipt);

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);

                return Result<ReceiptResponse>.Success(ToResponse(receipt));
            }
            catch (DbUpdateException)
            {
                // Most likely another request took the same number. Try again.
                _dbContext.Entry(receipt).State = EntityState.Detached;
            }
        }

        return Failure(TreasuryErrors.DocumentNumberConflict);
    }

    public async Task<PagedResult<ReceiptResponse>> GetAllAsync(
        PagedRequest request,
        string? search = null,
        DocumentStatus? status = null,
        Guid? branchId = null,
        Guid? customerId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IQueryable<Receipt> query = _dbContext.Receipts.AsNoTracking();

        if (status.HasValue)
        {
            var wanted = status.Value;
            query = query.Where(receipt => receipt.Status == wanted);
        }

        if (branchId.HasValue)
        {
            var wanted = branchId.Value;
            query = query.Where(receipt => receipt.BranchId == wanted);
        }

        if (customerId.HasValue)
        {
            var wanted = customerId.Value;
            query = query.Where(receipt => receipt.CustomerId == wanted);
        }

        if (fromDate.HasValue)
        {
            var from = fromDate.Value;
            query = query.Where(receipt => receipt.Date >= from);
        }

        if (toDate.HasValue)
        {
            var to = toDate.Value;
            query = query.Where(receipt => receipt.Date <= to);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(receipt => receipt.Number.Contains(term));
        }

        var ordered = query
            .OrderByDescending(receipt => receipt.Date)
            .ThenByDescending(receipt => receipt.Number);

        var totalCount = await ordered.CountAsync(cancellationToken);

        var receipts = await ordered
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<ReceiptResponse>(
            receipts.Select(ToResponse).ToList(),
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public async Task<Result<ReceiptResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var receipt = await _dbContext.Receipts
            .AsNoTracking()
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        return receipt is null
            ? Failure(TreasuryErrors.ReceiptNotFound)
            : Result<ReceiptResponse>.Success(ToResponse(receipt));
    }

    public async Task<Result<ReceiptResponse>> UpdateAsync(
        Guid id,
        UpdateReceiptRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var receipt = await _dbContext.Receipts
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (receipt is null)
            return Failure(TreasuryErrors.ReceiptNotFound);

        if (receipt.Status != DocumentStatus.Draft)
            return Failure(TreasuryErrors.DocumentNotDraft);

        // Check the references before touching the entity, so a failure changes nothing.
        var referenceError = await CheckReferencesAsync(
            receipt.BranchId,
            request.TreasuryAccountType,
            request.TreasuryAccountId,
            request.CustomerId,
            cancellationToken);

        if (referenceError is not null)
            return Failure(referenceError);

        try
        {
            receipt.UpdateDraft(
                request.Date,
                request.TreasuryAccountType,
                request.TreasuryAccountId,
                request.CustomerId,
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

        return Result<ReceiptResponse>.Success(ToResponse(receipt));
    }

    public async Task<Result<Guid>> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var receipt = await _dbContext.Receipts
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (receipt is null)
            return Result<Guid>.Failure(TreasuryErrors.ReceiptNotFound);

        if (receipt.Status != DocumentStatus.Draft)
            return Result<Guid>.Failure(TreasuryErrors.DocumentNotDraft);

        _dbContext.Receipts.Remove(receipt);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(id);
    }

    private async Task<Error?> CheckReferencesAsync(
        Guid branchId,
        TreasuryAccountType treasuryAccountType,
        Guid treasuryAccountId,
        Guid customerId,
        CancellationToken cancellationToken)
    {
        var branchError = await TreasuryDocumentChecks.CheckBranchAsync(
            _branchLookup, branchId, cancellationToken);

        if (branchError is not null)
            return branchError;

        var partyError = await TreasuryDocumentChecks.CheckPartyAsync(
            _partyLookup, PartyType.Customer, customerId, cancellationToken);

        if (partyError is not null)
            return partyError;

        return await TreasuryDocumentChecks.CheckTreasuryAccountAsync(
            _dbContext,
            treasuryAccountType,
            treasuryAccountId,
            branchId,
            cancellationToken);
    }

    private static Receipt NewReceipt(string number, CreateReceiptRequest request)
    {
        return new Receipt(
            number,
            request.BranchId,
            request.Date,
            request.TreasuryAccountType,
            request.TreasuryAccountId,
            request.CustomerId,
            request.Amount,
            request.Description);
    }

    private static Result<ReceiptResponse> Failure(Error error) =>
        Result<ReceiptResponse>.Failure(error);

    private static ReceiptResponse ToResponse(Receipt receipt)
    {
        return new ReceiptResponse(
            receipt.Id,
            receipt.Number,
            receipt.BranchId,
            receipt.Date,
            receipt.TreasuryAccountType,
            receipt.TreasuryAccountId,
            receipt.CustomerId,
            receipt.Amount,
            receipt.Description,
            receipt.Status,
            receipt.JournalEntryId,
            receipt.ConfirmedAtUtc,
            receipt.ReversalJournalEntryId,
            receipt.ReversedAtUtc,
            receipt.ReversalReason,
            receipt.CreatedAtUtc,
            receipt.UpdatedAtUtc);
    }
}
