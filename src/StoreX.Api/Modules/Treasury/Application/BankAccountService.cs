using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

public sealed class BankAccountService : IBankAccountService
{
    private readonly StoreXDbContext _dbContext;
    private readonly IAccountLookup _accountLookup;

    public BankAccountService(
        StoreXDbContext dbContext,
        IAccountLookup accountLookup)
    {
        _dbContext = dbContext;
        _accountLookup = accountLookup;
    }

    public async Task<Result<BankAccountResponse>> CreateAsync(
        CreateBankAccountRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        BankAccount bankAccount;

        try
        {
            bankAccount = new BankAccount(
                request.Code ?? string.Empty,
                request.Name ?? string.Empty,
                request.BankName ?? string.Empty,
                request.AccountNumber ?? string.Empty,
                request.AccountId);
        }
        catch (ArgumentException exception)
        {
            return Failure(TreasuryErrors.Validation(
                TreasuryHelpers.CleanMessage(exception)));
        }

        var accountError = await TreasuryHelpers.CheckAccountAsync(
            _accountLookup, request.AccountId, cancellationToken);

        if (accountError is not null)
            return Failure(accountError);

        var code = bankAccount.Code;
        var accountId = bankAccount.AccountId;

        if (await _dbContext.BankAccounts.AnyAsync(
                existing => existing.Code == code, cancellationToken))
            return Failure(TreasuryErrors.BankAccountDuplicateCode);

        var accountInUse =
            await _dbContext.Cashboxes.AnyAsync(
                existing => existing.AccountId == accountId, cancellationToken) ||
            await _dbContext.BankAccounts.AnyAsync(
                existing => existing.AccountId == accountId, cancellationToken);

        if (accountInUse)
            return Failure(TreasuryErrors.AccountInUse);

        _dbContext.BankAccounts.Add(bankAccount);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<BankAccountResponse>.Success(ToResponse(bankAccount));
    }

    public async Task<PagedResult<BankAccountResponse>> GetAllAsync(
        PagedRequest request,
        string? search = null,
        bool? isActive = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IQueryable<BankAccount> query = _dbContext.BankAccounts.AsNoTracking();

        if (isActive.HasValue)
        {
            var active = isActive.Value;
            query = query.Where(account => account.IsActive == active);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var upperTerm = term.ToUpperInvariant();

            query = query.Where(account =>
                account.Code.Contains(upperTerm) ||
                account.Name.Contains(term) ||
                account.BankName.Contains(term) ||
                account.AccountNumber.Contains(term));
        }

        var ordered = query.OrderBy(account => account.Code);

        var totalCount = await ordered.CountAsync(cancellationToken);

        var accounts = await ordered
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<BankAccountResponse>(
            accounts.Select(ToResponse).ToList(),
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public async Task<Result<BankAccountResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var bankAccount = await _dbContext.BankAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        return bankAccount is null
            ? Failure(TreasuryErrors.BankAccountNotFound)
            : Result<BankAccountResponse>.Success(ToResponse(bankAccount));
    }

    public async Task<Result<BankAccountResponse>> UpdateAsync(
        Guid id,
        UpdateBankAccountRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var bankAccount = await _dbContext.BankAccounts
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (bankAccount is null)
            return Failure(TreasuryErrors.BankAccountNotFound);

        try
        {
            bankAccount.UpdateDetails(
                request.Name ?? string.Empty,
                request.BankName ?? string.Empty,
                request.AccountNumber ?? string.Empty);
        }
        catch (ArgumentException exception)
        {
            return Failure(TreasuryErrors.Validation(
                TreasuryHelpers.CleanMessage(exception)));
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<BankAccountResponse>.Success(ToResponse(bankAccount));
    }

    public async Task<Result<BankAccountResponse>> ChangeStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        var bankAccount = await _dbContext.BankAccounts
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (bankAccount is null)
            return Failure(TreasuryErrors.BankAccountNotFound);

        bankAccount.SetActive(isActive);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<BankAccountResponse>.Success(ToResponse(bankAccount));
    }

    private static Result<BankAccountResponse> Failure(Error error) =>
        Result<BankAccountResponse>.Failure(error);

    private static BankAccountResponse ToResponse(BankAccount bankAccount)
    {
        return new BankAccountResponse(
            bankAccount.Id,
            bankAccount.Code,
            bankAccount.Name,
            bankAccount.BankName,
            bankAccount.AccountNumber,
            bankAccount.AccountId,
            bankAccount.IsActive,
            bankAccount.CreatedAtUtc,
            bankAccount.UpdatedAtUtc);
    }
}
