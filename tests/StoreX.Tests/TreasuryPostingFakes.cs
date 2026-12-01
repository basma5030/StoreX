using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Tests;

internal sealed class TreasuryFakeClock : IClock
{
    public DateTime UtcNow { get; set; } =
        new(2026, 2, 1, 10, 0, 0, DateTimeKind.Utc);
}

// Finds the accounts by system key (Receivables, Payables) for the posting tests.
internal sealed class TreasuryFakeSystemKeyLookup : IAccountLookup
{
    private readonly Dictionary<string, AccountLookupResponse> _byKey = [];

    public void Add(string systemKey, Guid accountId)
    {
        _byKey[systemKey] = new AccountLookupResponse(
            accountId, "SYS-" + systemKey, systemKey, systemKey, true, true);
    }

    public Task<AccountLookupResponse?> FindByIdAsync(
        Guid accountId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(
            _byKey.Values.FirstOrDefault(account => account.Id == accountId));
    }

    public Task<AccountLookupResponse?> FindBySystemKeyAsync(
        string systemKey,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_byKey.GetValueOrDefault(systemKey));
    }
}
