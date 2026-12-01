using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Application;

public sealed class AccountService : IAccountService, IAccountLookup
{
    private readonly StoreXDbContext _dbContext;

    public AccountService(StoreXDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<AccountLookupResponse?> FindByIdAsync(
        Guid accountId,
        CancellationToken cancellationToken = default)
    {
        var account = await _dbContext.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(
                account => account.Id == accountId,
                cancellationToken);

        return account is null ? null : ToLookup(account);
    }

    public async Task<AccountLookupResponse?> FindBySystemKeyAsync(
        string systemKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(systemKey))
            return null;

        var key = systemKey.Trim();

        var account = await _dbContext.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(
                account => account.SystemKey == key,
                cancellationToken);

        return account is null ? null : ToLookup(account);
    }

    public async Task<Result<AccountResponse>> CreateAsync(
        CreateAccountRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Code))
            return Fail(AccountErrors.Validation("Account code is required."));

        var code = request.Code.Trim().ToUpperInvariant();

        if (code.Length > Account.CodeMaxLength)
            return Fail(AccountErrors.Validation(
                $"Account code cannot exceed {Account.CodeMaxLength} characters."));

        var nameError = ValidateName(request.Name);

        if (nameError is not null)
            return Fail(nameError);

        if (!TryParseType(request.Type, out var type))
            return Fail(AccountErrors.Validation(
                "Account type must be one of: Asset, Liability, Equity, Revenue, Expense."));

        string? systemKey = null;

        if (!string.IsNullOrWhiteSpace(request.SystemKey))
        {
            systemKey = request.SystemKey.Trim();

            if (!SystemAccountKeys.All.Contains(systemKey))
                return Fail(AccountErrors.Validation(
                    $"'{systemKey}' is not a known system account key."));
        }

        var codeExists = await _dbContext.Accounts
            .AnyAsync(account => account.Code == code, cancellationToken);

        if (codeExists)
            return Fail(AccountErrors.DuplicateCode);

        if (systemKey is not null)
        {
            var keyExists = await _dbContext.Accounts
                .AnyAsync(account => account.SystemKey == systemKey, cancellationToken);

            if (keyExists)
                return Fail(AccountErrors.DuplicateSystemKey);
        }

        if (request.ParentId is { } parentId)
        {
            var parent = await _dbContext.Accounts
                .AsNoTracking()
                .FirstOrDefaultAsync(account => account.Id == parentId, cancellationToken);

            var parentError = ValidateParent(parent, type);

            if (parentError is not null)
                return Fail(parentError);
        }

        var newAccount = new Account(
            code,
            request.Name!,
            type,
            request.IsPostable,
            request.ParentId,
            systemKey);

        _dbContext.Accounts.Add(newAccount);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Result<AccountResponse>.Success(ToResponse(newAccount));
    }

    public async Task<PagedResult<AccountResponse>> GetAllAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var query = _dbContext.Accounts
            .AsNoTracking()
            .OrderBy(account => account.Code);

        var totalCount = await query.CountAsync(cancellationToken);

        var accounts = await query
            .Skip(request.Skip)
            .Take(request.SafePageSize)
            .ToListAsync(cancellationToken);

        var items = accounts.Select(ToResponse).ToList();

        return new PagedResult<AccountResponse>(
            items,
            request.SafePageNumber,
            request.SafePageSize,
            totalCount);
    }

    public async Task<Result<AccountResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var account = await _dbContext.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(account => account.Id == id, cancellationToken);

        if (account is null)
            return Fail(AccountErrors.NotFound);

        return Result<AccountResponse>.Success(ToResponse(account));
    }

    public async Task<Result<AccountResponse>> UpdateAsync(
        Guid id,
        UpdateAccountRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var account = await _dbContext.Accounts
            .FirstOrDefaultAsync(account => account.Id == id, cancellationToken);

        if (account is null)
            return Fail(AccountErrors.NotFound);

        var tokenError = CheckRowVersion(account, request.RowVersion);

        if (tokenError is not null)
            return Fail(tokenError);

        var nameError = ValidateName(request.Name);

        if (nameError is not null)
            return Fail(nameError);

        if (request.IsPostable && !account.IsPostable)
        {
            var hasChildren = await _dbContext.Accounts
                .AnyAsync(child => child.ParentId == id, cancellationToken);

            if (hasChildren)
                return Fail(AccountErrors.Validation(
                    "An account that has child accounts cannot be postable."));
        }

        account.UpdateDetails(request.Name!, request.IsPostable);

        var saveError = await TrySaveAsync(cancellationToken);

        if (saveError is not null)
            return Fail(saveError);

        return Result<AccountResponse>.Success(ToResponse(account));
    }

    public async Task<Result<AccountResponse>> ChangeStatusAsync(
        Guid id,
        bool isActive,
        string? rowVersion = null,
        CancellationToken cancellationToken = default)
    {
        var account = await _dbContext.Accounts
            .FirstOrDefaultAsync(account => account.Id == id, cancellationToken);

        if (account is null)
            return Fail(AccountErrors.NotFound);

        var tokenError = CheckRowVersion(account, rowVersion);

        if (tokenError is not null)
            return Fail(tokenError);

        if (!isActive)
        {
            if (account.SystemKey is not null)
                return Fail(AccountErrors.Validation(
                    "A system account cannot be deactivated."));

            var hasActiveChildren = await _dbContext.Accounts
                .AnyAsync(
                    child => child.ParentId == id && child.IsActive,
                    cancellationToken);

            if (hasActiveChildren)
                return Fail(AccountErrors.Validation(
                    "Deactivate the child accounts first."));
        }
        else if (account.ParentId is { } parentId)
        {
            var parentIsActive = await _dbContext.Accounts
                .AnyAsync(
                    parent => parent.Id == parentId && parent.IsActive,
                    cancellationToken);

            if (!parentIsActive)
                return Fail(AccountErrors.InvalidParent(
                    "Parent account is inactive."));
        }

        account.SetActive(isActive);

        var saveError = await TrySaveAsync(cancellationToken);

        if (saveError is not null)
            return Fail(saveError);

        return Result<AccountResponse>.Success(ToResponse(account));
    }

    // No token means "no concurrency check" (last writer wins).
    private static Error? CheckRowVersion(Account account, string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;

        if (!RowVersionToken.TryDecode(token, out var expected))
            return AccountErrors.Validation("RowVersion is not a valid value.");

        return RowVersionToken.Matches(account.RowVersion, expected)
            ? null
            : AccountErrors.Concurrency;
    }

    // Catches the race where another request saves between our read and write.
    private async Task<Error?> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return AccountErrors.Concurrency;
        }
    }

    private static Error? ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return AccountErrors.Validation("Account name is required.");

        if (name.Trim().Length > Account.NameMaxLength)
            return AccountErrors.Validation(
                $"Account name cannot exceed {Account.NameMaxLength} characters.");

        return null;
    }

    private static Error? ValidateParent(Account? parent, AccountType childType)
    {
        if (parent is null)
            return AccountErrors.InvalidParent("Parent account was not found.");

        if (!parent.IsActive)
            return AccountErrors.InvalidParent("Parent account is inactive.");

        if (parent.IsPostable)
            return AccountErrors.InvalidParent(
                "A postable account cannot have child accounts.");

        if (parent.Type != childType)
            return AccountErrors.InvalidParent(
                "A child account must have the same type as its parent.");

        return null;
    }

    private static bool TryParseType(string? value, out AccountType type)
    {
        type = default;

        if (string.IsNullOrWhiteSpace(value))
            return false;

        return Enum.TryParse(value.Trim(), ignoreCase: true, out type)
            && Enum.IsDefined(type);
    }

    private static Result<AccountResponse> Fail(Error error)
    {
        return Result<AccountResponse>.Failure(error);
    }

    private static AccountLookupResponse ToLookup(Account account)
    {
        return new AccountLookupResponse(
            account.Id,
            account.Code,
            account.Name,
            account.SystemKey,
            account.IsActive,
            account.IsPostable);
    }

    private static AccountResponse ToResponse(Account account)
    {
        return new AccountResponse(
            account.Id,
            account.Code,
            account.Name,
            account.Type.ToString(),
            account.ParentId,
            account.IsPostable,
            account.IsActive,
            account.SystemKey,
            account.CreatedAtUtc,
            account.UpdatedAtUtc,
            RowVersionToken.Encode(account.RowVersion));
    }
}
