using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public sealed class CashboxService : ICashboxService
{
    private readonly StoreXDbContext _dbContext;
    private readonly IBranchLookup _branchLookup;
    private readonly IAccountLookup _accountLookup;

    public CashboxService(
        StoreXDbContext dbContext,
        IBranchLookup branchLookup,
        IAccountLookup accountLookup)
    {
        _dbContext = dbContext;
        _branchLookup = branchLookup;
        _accountLookup = accountLookup;
    }

    public async Task<Result<CashboxResponse>> CreateAsync(
        CreateCashboxRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        Cashbox cashbox;

        try
        {
            cashbox = new Cashbox(
                request.Code ?? string.Empty,
                request.Name ?? string.Empty,
                request.BranchId,
                request.AccountId);
        }
        catch (ArgumentException exception)
        {
            return Failure(TreasuryErrors.Validation(
                TreasuryHelpers.CleanMessage(exception)));
        }

        var branch = await _branchLookup.FindByIdAsync(
            request.BranchId, cancellationToken);

        if (branch is null)
            return Failure(TreasuryErrors.BranchNotFound);

        if (!branch.IsActive)
            return Failure(TreasuryErrors.BranchInactive);

        var accountError = await TreasuryHelpers.CheckAccountAsync(
            _accountLookup, request.AccountId, cancellationToken);

        if (accountError is not null)
            return Failure(accountError);

        var code = cashbox.Code;
        var branchId = cashbox.BranchId;
        var accountId = cashbox.AccountId;

        if (await _dbContext.Cashboxes.AnyAsync(
                existing => existing.Code == code, cancellationToken))
            return Failure(TreasuryErrors.CashboxDuplicateCode);

        if (await _dbContext.Cashboxes.AnyAsync(
                existing => existing.BranchId == branchId, cancellationToken))
            return Failure(TreasuryErrors.BranchAlreadyHasCashbox);

        var accountInUse =
            await _dbContext.Cashboxes.AnyAsync(
                existing => existing.AccountId == accountId, cancellationToken) ||
            await _dbContext.BankAccounts.AnyAsync(
                existing => existing.AccountId == accountId, cancellationToken);

        if (accountInUse)
            return Failure(TreasuryErrors.AccountInUse);

        _dbContext.Cashboxes.Add(cashbox);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<CashboxResponse>.Success(ToResponse(cashbox));
    }

    public async Task<PagedResult<CashboxResponse>> GetAllAsync(
        PagedRequest request,
        string? search = null,
        bool? isActive = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IQueryable<Cashbox> query = _dbContext.Cashboxes.AsNoTracking();

        if (isActive.HasValue)
        {
            var active = isActive.Value;
            query = query.Where(cashbox => cashbox.IsActive == active);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var upperTerm = term.ToUpperInvariant();

            query = query.Where(cashbox =>
                cashbox.Code.Contains(upperTerm) ||
                cashbox.Name.Contains(term));
        }

        var ordered = query.OrderBy(cashbox => cashbox.Code);

        var totalCount = await ordered.CountAsync(cancellationToken);

        var cashboxes = await ordered
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<CashboxResponse>(
            cashboxes.Select(ToResponse).ToList(),
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public async Task<Result<CashboxResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var cashbox = await _dbContext.Cashboxes
            .AsNoTracking()
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        return cashbox is null
            ? Failure(TreasuryErrors.CashboxNotFound)
            : Result<CashboxResponse>.Success(ToResponse(cashbox));
    }

    public async Task<Result<CashboxResponse>> UpdateAsync(
        Guid id,
        UpdateCashboxRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var cashbox = await _dbContext.Cashboxes
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (cashbox is null)
            return Failure(TreasuryErrors.CashboxNotFound);

        try
        {
            cashbox.UpdateDetails(request.Name ?? string.Empty);
        }
        catch (ArgumentException exception)
        {
            return Failure(TreasuryErrors.Validation(
                TreasuryHelpers.CleanMessage(exception)));
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<CashboxResponse>.Success(ToResponse(cashbox));
    }

    public async Task<Result<CashboxResponse>> ChangeStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        var cashbox = await _dbContext.Cashboxes
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (cashbox is null)
            return Failure(TreasuryErrors.CashboxNotFound);

        cashbox.SetActive(isActive);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<CashboxResponse>.Success(ToResponse(cashbox));
    }

    private static Result<CashboxResponse> Failure(Error error) =>
        Result<CashboxResponse>.Failure(error);

    private static CashboxResponse ToResponse(Cashbox cashbox)
    {
        return new CashboxResponse(
            cashbox.Id,
            cashbox.Code,
            cashbox.Name,
            cashbox.BranchId,
            cashbox.AccountId,
            cashbox.IsActive,
            cashbox.CreatedAtUtc,
            cashbox.UpdatedAtUtc);
    }
}
