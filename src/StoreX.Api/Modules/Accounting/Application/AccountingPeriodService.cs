using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Application;

public sealed class AccountingPeriodService
    : IAccountingPeriodService, IAccountingPeriodLookup
{
    private readonly StoreXDbContext _dbContext;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public AccountingPeriodService(
        StoreXDbContext dbContext,
        IClock clock,
        ICurrentUser currentUser)
    {
        _dbContext = dbContext;
        _clock = clock;
        _currentUser = currentUser;
    }

    public async Task<AccountingPeriodLookupResponse?> FindByDateAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        var period = await _dbContext.AccountingPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(
                period => period.StartDate <= date && period.EndDate >= date,
                cancellationToken);

        if (period is null)
            return null;

        return new AccountingPeriodLookupResponse(
            period.Id,
            period.Name,
            period.StartDate,
            period.EndDate,
            period.IsOpen);
    }

    public async Task<Result<AccountingPeriodResponse>> CreateAsync(
        CreateAccountingPeriodRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validationError = Validate(
            request.Name, request.StartDate, request.EndDate);

        if (validationError is not null)
            return Fail(validationError);

        var startDate = request.StartDate!.Value;
        var endDate = request.EndDate!.Value;

        var overlaps = await OverlapsAsync(
            startDate, endDate, excludedId: null, cancellationToken);

        if (overlaps)
            return Fail(AccountingPeriodErrors.Overlap);

        var period = new AccountingPeriod(request.Name!, startDate, endDate);

        _dbContext.AccountingPeriods.Add(period);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<AccountingPeriodResponse>.Success(ToResponse(period));
    }

    public async Task<PagedResult<AccountingPeriodResponse>> GetAllAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var query = _dbContext.AccountingPeriods
            .AsNoTracking()
            .OrderBy(period => period.StartDate);

        var totalCount = await query.CountAsync(cancellationToken);

        var periods = await query
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        var items = periods.Select(ToResponse).ToList();

        return new PagedResult<AccountingPeriodResponse>(
            items,
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public async Task<Result<AccountingPeriodResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var period = await _dbContext.AccountingPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(period => period.Id == id, cancellationToken);

        if (period is null)
            return Fail(AccountingPeriodErrors.NotFound);

        return Result<AccountingPeriodResponse>.Success(ToResponse(period));
    }

    public async Task<Result<AccountingPeriodResponse>> UpdateAsync(
        Guid id,
        UpdateAccountingPeriodRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var period = await _dbContext.AccountingPeriods
            .FirstOrDefaultAsync(period => period.Id == id, cancellationToken);

        if (period is null)
            return Fail(AccountingPeriodErrors.NotFound);

        var tokenError = CheckRowVersion(period, request.RowVersion);

        if (tokenError is not null)
            return Fail(tokenError);

        if (!period.IsOpen)
            return Fail(AccountingPeriodErrors.AlreadyClosed);

        var validationError = Validate(
            request.Name, request.StartDate, request.EndDate);

        if (validationError is not null)
            return Fail(validationError);

        var startDate = request.StartDate!.Value;
        var endDate = request.EndDate!.Value;

        var overlaps = await OverlapsAsync(
            startDate, endDate, excludedId: id, cancellationToken);

        if (overlaps)
            return Fail(AccountingPeriodErrors.Overlap);

        period.UpdateDetails(request.Name!, startDate, endDate);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail(AccountingPeriodErrors.Concurrency);
        }

        return Result<AccountingPeriodResponse>.Success(ToResponse(period));
    }

    public async Task<Result<AccountingPeriodResponse>> CloseAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var period = await _dbContext.AccountingPeriods
            .FirstOrDefaultAsync(period => period.Id == id, cancellationToken);

        if (period is null)
            return Fail(AccountingPeriodErrors.NotFound);

        if (!period.IsOpen)
            return Fail(AccountingPeriodErrors.AlreadyClosed);

        period.Close(_clock.UtcNow, _currentUser.UserId?.ToString());

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<AccountingPeriodResponse>.Success(ToResponse(period));
    }

    public async Task<Result<AccountingPeriodResponse>> ReopenAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var period = await _dbContext.AccountingPeriods
            .FirstOrDefaultAsync(period => period.Id == id, cancellationToken);

        if (period is null)
            return Fail(AccountingPeriodErrors.NotFound);

        if (period.IsOpen)
            return Fail(AccountingPeriodErrors.AlreadyOpen);

        period.Reopen();

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<AccountingPeriodResponse>.Success(ToResponse(period));
    }

    private Task<bool> OverlapsAsync(
        DateOnly startDate,
        DateOnly endDate,
        Guid? excludedId,
        CancellationToken cancellationToken)
    {
        return _dbContext.AccountingPeriods.AnyAsync(
            period =>
                period.Id != excludedId &&
                period.StartDate <= endDate &&
                period.EndDate >= startDate,
            cancellationToken);
    }

    // No token means "no concurrency check" (last writer wins).
    private static Error? CheckRowVersion(AccountingPeriod period, string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;

        if (!RowVersionToken.TryDecode(token, out var expected))
            return AccountingPeriodErrors.Validation(
                "RowVersion is not a valid value.");

        return RowVersionToken.Matches(period.RowVersion, expected)
            ? null
            : AccountingPeriodErrors.Concurrency;
    }

    private static Error? Validate(
        string? name,
        DateOnly? startDate,
        DateOnly? endDate)
    {
        if (string.IsNullOrWhiteSpace(name))
            return AccountingPeriodErrors.Validation("Period name is required.");

        if (name.Trim().Length > AccountingPeriod.NameMaxLength)
            return AccountingPeriodErrors.Validation(
                $"Period name cannot exceed {AccountingPeriod.NameMaxLength} characters.");

        if (startDate is null)
            return AccountingPeriodErrors.Validation("Start date is required.");

        if (endDate is null)
            return AccountingPeriodErrors.Validation("End date is required.");

        if (startDate > endDate)
            return AccountingPeriodErrors.Validation(
                "Start date must be on or before the end date.");

        return null;
    }

    private static Result<AccountingPeriodResponse> Fail(Error error)
    {
        return Result<AccountingPeriodResponse>.Failure(error);
    }

    private static AccountingPeriodResponse ToResponse(AccountingPeriod period)
    {
        return new AccountingPeriodResponse(
            period.Id,
            period.Name,
            period.StartDate,
            period.EndDate,
            period.Status.ToString(),
            period.ClosedAtUtc,
            period.ClosedBy,
            period.CreatedAtUtc,
            period.UpdatedAtUtc,
            RowVersionToken.Encode(period.RowVersion));
    }
}
