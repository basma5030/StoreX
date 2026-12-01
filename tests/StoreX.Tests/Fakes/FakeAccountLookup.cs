using StoreX.Api.Modules.Accounting.Contracts;

namespace StoreX.Tests.Fakes;

public sealed class FakeAccountLookup : IAccountLookup
{
    private readonly Dictionary<Guid, AccountLookupResponse> _accounts = [];

    public AccountLookupResponse Add(
        string systemKey,
        bool isActive = true,
        bool isPostable = true)
    {
        var account = new AccountLookupResponse(
            Guid.NewGuid(),
            systemKey,
            systemKey,
            systemKey,
            isActive,
            isPostable);

        _accounts[account.Id] = account;

        return account;
    }

    public static FakeAccountLookup WithAllSystemAccounts()
    {
        var fake = new FakeAccountLookup();

        foreach (var key in SystemAccountKeys.All)
            fake.Add(key);

        return fake;
    }

    public Task<AccountLookupResponse?> FindByIdAsync(
        Guid accountId,
        CancellationToken cancellationToken = default)
    {
        _accounts.TryGetValue(accountId, out var account);

        return Task.FromResult(account);
    }

    public Task<AccountLookupResponse?> FindBySystemKeyAsync(
        string systemKey,
        CancellationToken cancellationToken = default)
    {
        var account = _accounts.Values.FirstOrDefault(
            candidate => candidate.SystemKey == systemKey);

        return Task.FromResult(account);
    }
}
