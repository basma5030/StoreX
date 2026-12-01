namespace StoreX.Api.Modules.Accounting.Contracts;

/// <summary>
/// Read-only account lookups for other modules.
/// Both methods return null when the account does not exist.
/// An inactive account is returned with IsActive = false, so the caller
/// decides how to react.
/// </summary>
public interface IAccountLookup
{
    Task<AccountLookupResponse?> FindByIdAsync(
        Guid accountId,
        CancellationToken cancellationToken = default);

    Task<AccountLookupResponse?> FindBySystemKeyAsync(
        string systemKey,
        CancellationToken cancellationToken = default);
}
