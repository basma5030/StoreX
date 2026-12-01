using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Organization.Contracts;

namespace StoreX.Tests;

internal sealed class TreasuryFakeBranchLookup : IBranchLookup
{
    private readonly Dictionary<Guid, BranchLookupResponse> _branches = [];

    public BranchLookupResponse Add(bool isActive = true)
    {
        var id = Guid.NewGuid();

        var branch = new BranchLookupResponse(
            id, "BR-" + id.ToString("N")[..6], "Branch", isActive);

        _branches[id] = branch;

        return branch;
    }

    public Task<BranchLookupResponse?> FindByIdAsync(
        Guid branchId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_branches.GetValueOrDefault(branchId));
    }
}

internal sealed class TreasuryFakeAccountLookup : IAccountLookup
{
    private readonly Dictionary<Guid, AccountLookupResponse> _accounts = [];

    public AccountLookupResponse Add(
        bool isActive = true,
        bool isPostable = true)
    {
        var id = Guid.NewGuid();

        var account = new AccountLookupResponse(
            id, "A-" + id.ToString("N")[..6], "Account", null, isActive, isPostable);

        _accounts[id] = account;

        return account;
    }

    public Task<AccountLookupResponse?> FindByIdAsync(
        Guid accountId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_accounts.GetValueOrDefault(accountId));
    }

    public Task<AccountLookupResponse?> FindBySystemKeyAsync(
        string systemKey,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<AccountLookupResponse?>(null);
    }
}
