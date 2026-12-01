using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Shared;
using StoreX.Tests.Fakes;

namespace StoreX.Tests.Fakes;

public class FakesTests
{
    [Fact]
    public async Task AccountLookup_Should_Find_System_Account_By_Key_And_Id()
    {
        var lookup = FakeAccountLookup.WithAllSystemAccounts();

        var byKey = await lookup.FindBySystemKeyAsync(SystemAccountKeys.Cash);
        var byId = await lookup.FindByIdAsync(byKey!.Id);

        Assert.NotNull(byKey);
        Assert.Equal(SystemAccountKeys.Cash, byKey.SystemKey);
        Assert.Equal(byKey, byId);
    }

    [Fact]
    public async Task AccountLookup_Should_Return_Null_For_Unknown_Account()
    {
        var lookup = new FakeAccountLookup();

        Assert.Null(await lookup.FindByIdAsync(Guid.NewGuid()));
        Assert.Null(await lookup.FindBySystemKeyAsync("Unknown"));
    }

    [Fact]
    public async Task AccountLookup_Should_Return_Inactive_Account_With_Flag()
    {
        var lookup = new FakeAccountLookup();
        var added = lookup.Add(SystemAccountKeys.Bank, isActive: false);

        var found = await lookup.FindByIdAsync(added.Id);

        Assert.NotNull(found);
        Assert.False(found.IsActive);
    }

    [Fact]
    public async Task PartyLookup_Should_Find_Party_Only_With_Matching_Type()
    {
        var lookup = new FakePartyLookup();
        var customer = lookup.Add(PartyType.Customer);

        Assert.NotNull(await lookup.FindAsync(PartyType.Customer, customer.Id));
        Assert.Null(await lookup.FindAsync(PartyType.Supplier, customer.Id));
    }

    [Fact]
    public async Task PartyLookup_Should_Return_Archived_Party_With_Flag()
    {
        var lookup = new FakePartyLookup();
        var archived = lookup.Add(PartyType.Supplier, isArchived: true);

        var found = await lookup.FindAsync(PartyType.Supplier, archived.Id);

        Assert.NotNull(found);
        Assert.True(found.IsArchived);
    }

    [Fact]
    public async Task PartyLookup_FindMany_Should_Skip_Missing_Parties()
    {
        var lookup = new FakePartyLookup();
        var customer = lookup.Add(PartyType.Customer);
        var supplier = lookup.Add(PartyType.Supplier);

        var found = await lookup.FindManyAsync(
        [
            new PartyKey(PartyType.Customer, customer.Id),
            new PartyKey(PartyType.Supplier, supplier.Id),
            new PartyKey(PartyType.Customer, Guid.NewGuid())
        ]);

        Assert.Equal(2, found.Count);
    }

    [Fact]
    public async Task PostingService_Should_Record_Posted_Request_And_Return_Id()
    {
        var posting = new FakePostingService();
        var request = new PostJournalEntryRequest(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 22),
            "Treasury.Receipt",
            Guid.NewGuid(),
            "Test entry",
            []);

        var result = await posting.PostAsync(request);

        Assert.True(result.IsSuccess);
        Assert.NotEqual(Guid.Empty, result.Value);
        Assert.Single(posting.PostedRequests);
    }

    [Fact]
    public async Task PostingService_Should_Fail_When_NextError_Is_Set()
    {
        var error = new Error("Accounting.Test", "Simulated failure.");
        var posting = new FakePostingService { NextError = error };
        var request = new PostJournalEntryRequest(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 22),
            "Treasury.Receipt",
            Guid.NewGuid(),
            "Test entry",
            []);

        var posted = await posting.PostAsync(request);
        var reversed = await posting.ReverseAsync(Guid.NewGuid(), "reason");

        Assert.True(posted.IsFailure);
        Assert.Equal(error, posted.Error);
        Assert.True(reversed.IsFailure);
        Assert.Empty(posting.PostedRequests);
        Assert.Empty(posting.Reversals);
    }

    [Fact]
    public async Task PartyLedgerQuery_Should_Return_Zero_For_Unknown_Party()
    {
        var ledger = new FakePartyLedgerQuery();

        var balance = await ledger.GetBalanceAsync(
            PartyType.Customer,
            Guid.NewGuid(),
            new DateOnly(2026, 11, 22));

        Assert.Equal(0m, balance.Balance);
    }

    [Fact]
    public async Task PartyLedgerQuery_Should_Return_Configured_Balance()
    {
        var ledger = new FakePartyLedgerQuery();
        var supplierId = Guid.NewGuid();
        ledger.SetBalance(PartyType.Supplier, supplierId, -500m);

        var balance = await ledger.GetBalanceAsync(
            PartyType.Supplier,
            supplierId,
            new DateOnly(2026, 11, 22));

        Assert.Equal(-500m, balance.Balance);
        Assert.Equal(500m, balance.TotalCredit);
        Assert.Equal(0m, balance.TotalDebit);
    }
}
