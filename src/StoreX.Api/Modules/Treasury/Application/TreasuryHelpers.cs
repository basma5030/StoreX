using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Application;

internal static class TreasuryHelpers
{
    // The accounting account must exist, be active and accept postings.
    public static async Task<Error?> CheckAccountAsync(
        IAccountLookup accountLookup,
        Guid accountId,
        CancellationToken cancellationToken)
    {
        if (accountId == Guid.Empty)
            return TreasuryErrors.Validation("Account id is required.");

        var account = await accountLookup.FindByIdAsync(
            accountId, cancellationToken);

        if (account is null)
            return TreasuryErrors.AccountNotFound;

        if (!account.IsActive)
            return TreasuryErrors.AccountInactive;

        if (!account.IsPostable)
            return TreasuryErrors.AccountNotPostable;

        return null;
    }

    // ArgumentException appends " (Parameter 'x')" to its message.
    public static string CleanMessage(ArgumentException exception)
    {
        var message = exception.Message;
        var index = message.IndexOf(" (Parameter", StringComparison.Ordinal);

        return index > 0 ? message[..index] : message;
    }
}
