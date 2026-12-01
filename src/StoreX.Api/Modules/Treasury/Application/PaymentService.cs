using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public sealed class PaymentService : IPaymentService
{
    private const string NumberPrefix = "PAY-";
    private const int MaxNumberAttempts = 3;

    private readonly StoreXDbContext _dbContext;
    private readonly IBranchLookup _branchLookup;
    private readonly IPartyLookup _partyLookup;

    public PaymentService(
        StoreXDbContext dbContext,
        IBranchLookup branchLookup,
        IPartyLookup partyLookup)
    {
        _dbContext = dbContext;
        _branchLookup = branchLookup;
        _partyLookup = partyLookup;
    }

    public async Task<Result<PaymentResponse>> CreateAsync(
        CreatePaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Validate the fields first with a placeholder number.
        try
        {
            _ = NewPayment(NumberPrefix + "000000", request);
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
            request.SupplierId,
            cancellationToken);

        if (referenceError is not null)
            return Failure(referenceError);

        for (var attempt = 1; attempt <= MaxNumberAttempts; attempt++)
        {
            var lastNumber = await _dbContext.Payments
                .AsNoTracking()
                .Where(existing => existing.Number.StartsWith(NumberPrefix))
                .OrderByDescending(existing => existing.Number.Length)
                .ThenByDescending(existing => existing.Number)
                .Select(existing => existing.Number)
                .FirstOrDefaultAsync(cancellationToken);

            var payment = NewPayment(
                TreasuryNumbering.Next(NumberPrefix, lastNumber), request);

            _dbContext.Payments.Add(payment);

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);

                return Result<PaymentResponse>.Success(ToResponse(payment));
            }
            catch (DbUpdateException)
            {
                // Most likely another request took the same number. Try again.
                _dbContext.Entry(payment).State = EntityState.Detached;
            }
        }

        return Failure(TreasuryErrors.DocumentNumberConflict);
    }

    public async Task<PagedResult<PaymentResponse>> GetAllAsync(
        PagedRequest request,
        string? search = null,
        DocumentStatus? status = null,
        Guid? branchId = null,
        Guid? supplierId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IQueryable<Payment> query = _dbContext.Payments.AsNoTracking();

        if (status.HasValue)
        {
            var wanted = status.Value;
            query = query.Where(payment => payment.Status == wanted);
        }

        if (branchId.HasValue)
        {
            var wanted = branchId.Value;
            query = query.Where(payment => payment.BranchId == wanted);
        }

        if (supplierId.HasValue)
        {
            var wanted = supplierId.Value;
            query = query.Where(payment => payment.SupplierId == wanted);
        }

        if (fromDate.HasValue)
        {
            var from = fromDate.Value;
            query = query.Where(payment => payment.Date >= from);
        }

        if (toDate.HasValue)
        {
            var to = toDate.Value;
            query = query.Where(payment => payment.Date <= to);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(payment => payment.Number.Contains(term));
        }

        var ordered = query
            .OrderByDescending(payment => payment.Date)
            .ThenByDescending(payment => payment.Number);

        var totalCount = await ordered.CountAsync(cancellationToken);

        var payments = await ordered
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<PaymentResponse>(
            payments.Select(ToResponse).ToList(),
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public async Task<Result<PaymentResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var payment = await _dbContext.Payments
            .AsNoTracking()
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        return payment is null
            ? Failure(TreasuryErrors.PaymentNotFound)
            : Result<PaymentResponse>.Success(ToResponse(payment));
    }

    public async Task<Result<PaymentResponse>> UpdateAsync(
        Guid id,
        UpdatePaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var payment = await _dbContext.Payments
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (payment is null)
            return Failure(TreasuryErrors.PaymentNotFound);

        if (payment.Status != DocumentStatus.Draft)
            return Failure(TreasuryErrors.DocumentNotDraft);

        // Check the references before touching the entity, so a failure changes nothing.
        var referenceError = await CheckReferencesAsync(
            payment.BranchId,
            request.TreasuryAccountType,
            request.TreasuryAccountId,
            request.SupplierId,
            cancellationToken);

        if (referenceError is not null)
            return Failure(referenceError);

        try
        {
            payment.UpdateDraft(
                request.Date,
                request.TreasuryAccountType,
                request.TreasuryAccountId,
                request.SupplierId,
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

        return Result<PaymentResponse>.Success(ToResponse(payment));
    }

    public async Task<Result<Guid>> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var payment = await _dbContext.Payments
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (payment is null)
            return Result<Guid>.Failure(TreasuryErrors.PaymentNotFound);

        if (payment.Status != DocumentStatus.Draft)
            return Result<Guid>.Failure(TreasuryErrors.DocumentNotDraft);

        _dbContext.Payments.Remove(payment);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(id);
    }

    private async Task<Error?> CheckReferencesAsync(
        Guid branchId,
        TreasuryAccountType treasuryAccountType,
        Guid treasuryAccountId,
        Guid supplierId,
        CancellationToken cancellationToken)
    {
        var branchError = await TreasuryDocumentChecks.CheckBranchAsync(
            _branchLookup, branchId, cancellationToken);

        if (branchError is not null)
            return branchError;

        var partyError = await TreasuryDocumentChecks.CheckPartyAsync(
            _partyLookup, PartyType.Supplier, supplierId, cancellationToken);

        if (partyError is not null)
            return partyError;

        return await TreasuryDocumentChecks.CheckTreasuryAccountAsync(
            _dbContext,
            treasuryAccountType,
            treasuryAccountId,
            branchId,
            cancellationToken);
    }

    private static Payment NewPayment(string number, CreatePaymentRequest request)
    {
        return new Payment(
            number,
            request.BranchId,
            request.Date,
            request.TreasuryAccountType,
            request.TreasuryAccountId,
            request.SupplierId,
            request.Amount,
            request.Description);
    }

    private static Result<PaymentResponse> Failure(Error error) =>
        Result<PaymentResponse>.Failure(error);

    private static PaymentResponse ToResponse(Payment payment)
    {
        return new PaymentResponse(
            payment.Id,
            payment.Number,
            payment.BranchId,
            payment.Date,
            payment.TreasuryAccountType,
            payment.TreasuryAccountId,
            payment.SupplierId,
            payment.Amount,
            payment.Description,
            payment.Status,
            payment.JournalEntryId,
            payment.ConfirmedAtUtc,
            payment.ReversalJournalEntryId,
            payment.ReversedAtUtc,
            payment.ReversalReason,
            payment.CreatedAtUtc,
            payment.UpdatedAtUtc);
    }
}
