using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class AccountServiceTests
{
    // ---------- Create ----------

    [Fact]
    public async Task CreateAsync_WithValidRequest_ShouldNormalizeCodeAndReturnAccount()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var result = await service.CreateAsync(Request("cash-01", "  Main Cash  "));

        Assert.True(result.IsSuccess);
        Assert.Equal("CASH-01", result.Value!.Code);
        Assert.Equal("Main Cash", result.Value.Name);
        Assert.Equal("Asset", result.Value.Type);
        Assert.True(result.Value.IsPostable);
        Assert.True(result.Value.IsActive);
        Assert.Null(result.Value.ParentId);
        Assert.Null(result.Value.SystemKey);
    }

    [Fact]
    public async Task CreateAsync_WithDuplicateCode_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        await CreateOkAsync(service, Request("A1"));

        var result = await service.CreateAsync(Request("A1", "Another"));

        AssertFailure(result, AccountErrors.DuplicateCodeCode);
    }

    [Fact]
    public async Task CreateAsync_DuplicateCodeCheck_ShouldIgnoreCase()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        await CreateOkAsync(service, Request("a1"));

        var result = await service.CreateAsync(Request("A1", "Another"));

        AssertFailure(result, AccountErrors.DuplicateCodeCode);
    }

    [Fact]
    public async Task CreateAsync_WithBlankCode_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var result = await service.CreateAsync(Request("   "));

        AssertFailure(result, AccountErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithTooLongCode_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var result = await service.CreateAsync(
            Request(new string('A', Account.CodeMaxLength + 1)));

        AssertFailure(result, AccountErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithBlankName_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var result = await service.CreateAsync(Request("A1", "   "));

        AssertFailure(result, AccountErrors.ValidationCode);
    }

    [Theory]
    [InlineData("Banana")]
    [InlineData("99")]
    [InlineData("")]
    [InlineData(null)]
    public async Task CreateAsync_WithInvalidType_ShouldFail(string? type)
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var result = await service.CreateAsync(Request("A1", type: type));

        AssertFailure(result, AccountErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_TypeShouldBeCaseInsensitive()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var account = await CreateOkAsync(service, Request("L1", type: "liability"));

        Assert.Equal("Liability", account.Type);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownSystemKey_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var result = await service.CreateAsync(
            Request("A1", systemKey: "NotAKey"));

        AssertFailure(result, AccountErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithDuplicateSystemKey_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        await CreateOkAsync(
            service, Request("A1", systemKey: SystemAccountKeys.Cash));

        var result = await service.CreateAsync(
            Request("A2", systemKey: SystemAccountKeys.Cash));

        AssertFailure(result, AccountErrors.DuplicateSystemKeyCode);
    }

    [Fact]
    public async Task CreateAsync_WithSystemKey_ShouldSetKey()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var account = await CreateOkAsync(
            service, Request("A1", systemKey: SystemAccountKeys.Bank));

        Assert.Equal(SystemAccountKeys.Bank, account.SystemKey);
    }

    // ---------- Tree rules ----------

    [Fact]
    public async Task CreateAsync_ChildUnderGroupOfSameType_ShouldSucceed()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var group = await CreateGroupAsync(service, "1000");

        var child = await CreateOkAsync(
            service, Request("1100", parentId: group.Id));

        Assert.Equal(group.Id, child.ParentId);
    }

    [Fact]
    public async Task CreateAsync_WithMissingParent_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var result = await service.CreateAsync(
            Request("1100", parentId: Guid.NewGuid()));

        AssertFailure(result, AccountErrors.InvalidParentCode);
    }

    [Fact]
    public async Task CreateAsync_UnderPostableParent_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var postable = await CreateOkAsync(
            service, Request("1000", isPostable: true));

        var result = await service.CreateAsync(
            Request("1100", parentId: postable.Id));

        AssertFailure(result, AccountErrors.InvalidParentCode);
    }

    [Fact]
    public async Task CreateAsync_ChildWithDifferentTypeThanParent_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var group = await CreateGroupAsync(service, "1000", type: "Asset");

        var result = await service.CreateAsync(
            Request("1100", type: "Liability", parentId: group.Id));

        AssertFailure(result, AccountErrors.InvalidParentCode);
    }

    [Fact]
    public async Task CreateAsync_UnderInactiveParent_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var group = await CreateGroupAsync(service, "1000");
        await service.ChangeStatusAsync(group.Id, false);

        var result = await service.CreateAsync(
            Request("1100", parentId: group.Id));

        AssertFailure(result, AccountErrors.InvalidParentCode);
    }

    // ---------- Update ----------

    [Fact]
    public async Task UpdateAsync_ShouldChangeNameAndPostableFlag()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var account = await CreateOkAsync(
            service, Request("A1", "Old Name", isPostable: true));

        var result = await service.UpdateAsync(
            account.Id, new UpdateAccountRequest("  New Name  ", false));

        Assert.True(result.IsSuccess);
        Assert.Equal("New Name", result.Value!.Name);
        Assert.False(result.Value.IsPostable);

        var reloaded = await service.GetByIdAsync(account.Id);

        Assert.Equal("New Name", reloaded.Value!.Name);
        Assert.False(reloaded.Value.IsPostable);
        Assert.Equal("A1", reloaded.Value.Code);
        Assert.Equal("Asset", reloaded.Value.Type);
    }

    [Fact]
    public async Task UpdateAsync_MakingAccountWithChildrenPostable_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var group = await CreateGroupAsync(service, "1000");
        await CreateOkAsync(service, Request("1100", parentId: group.Id));

        var result = await service.UpdateAsync(
            group.Id, new UpdateAccountRequest("Assets", true));

        AssertFailure(result, AccountErrors.ValidationCode);
    }

    [Fact]
    public async Task UpdateAsync_WhenAccountDoesNotExist_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var result = await service.UpdateAsync(
            Guid.NewGuid(), new UpdateAccountRequest("Name", true));

        AssertFailure(result, AccountErrors.NotFoundCode);
    }

    [Fact]
    public async Task UpdateAsync_WithBlankName_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var account = await CreateOkAsync(service, Request("A1"));

        var result = await service.UpdateAsync(
            account.Id, new UpdateAccountRequest("  ", true));

        AssertFailure(result, AccountErrors.ValidationCode);
    }

    // ---------- Status ----------

    [Fact]
    public async Task ChangeStatusAsync_ShouldDeactivateAndReactivate()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var account = await CreateOkAsync(service, Request("A1"));

        var deactivated = await service.ChangeStatusAsync(account.Id, false);

        Assert.True(deactivated.IsSuccess);
        Assert.False(deactivated.Value!.IsActive);

        var reactivated = await service.ChangeStatusAsync(account.Id, true);

        Assert.True(reactivated.IsSuccess);
        Assert.True(reactivated.Value!.IsActive);
    }

    [Fact]
    public async Task ChangeStatusAsync_DeactivatingSystemAccount_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var account = await CreateOkAsync(
            service, Request("A1", systemKey: SystemAccountKeys.Cash));

        var result = await service.ChangeStatusAsync(account.Id, false);

        AssertFailure(result, AccountErrors.ValidationCode);
    }

    [Fact]
    public async Task ChangeStatusAsync_DeactivatingParentWithActiveChildren_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var group = await CreateGroupAsync(service, "1000");
        await CreateOkAsync(service, Request("1100", parentId: group.Id));

        var result = await service.ChangeStatusAsync(group.Id, false);

        AssertFailure(result, AccountErrors.ValidationCode);
    }

    [Fact]
    public async Task ChangeStatusAsync_ActivatingChildUnderInactiveParent_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var group = await CreateGroupAsync(service, "1000");
        var child = await CreateOkAsync(
            service, Request("1100", parentId: group.Id));

        await service.ChangeStatusAsync(child.Id, false);
        await service.ChangeStatusAsync(group.Id, false);

        var result = await service.ChangeStatusAsync(child.Id, true);

        AssertFailure(result, AccountErrors.InvalidParentCode);
    }

    [Fact]
    public async Task ChangeStatusAsync_WhenAccountDoesNotExist_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var result = await service.ChangeStatusAsync(Guid.NewGuid(), false);

        AssertFailure(result, AccountErrors.NotFoundCode);
    }

    // ---------- Queries ----------

    [Fact]
    public async Task GetAllAsync_ShouldOrderByCodeAndPage()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        foreach (var code in new[] { "A5", "A2", "A4", "A1", "A3" })
            await CreateOkAsync(service, Request(code));

        var page = await service.GetAllAsync(
            new PagedRequest { PageNumber = 2, PageSize = 2 });

        Assert.Equal(new[] { "A3", "A4" }, page.Items.Select(item => item.Code));
        Assert.Equal(5, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
        Assert.True(page.HasPreviousPage);
        Assert.True(page.HasNextPage);
    }

    [Fact]
    public async Task GetByIdAsync_WhenAccountExists_ShouldReturnIt()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var account = await CreateOkAsync(service, Request("A1"));

        var result = await service.GetByIdAsync(account.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(account.Id, result.Value!.Id);
    }

    [Fact]
    public async Task GetByIdAsync_WhenAccountDoesNotExist_ShouldFail()
    {
        using var context = CreateContext();
        var service = new AccountService(context);

        var result = await service.GetByIdAsync(Guid.NewGuid());

        AssertFailure(result, AccountErrors.NotFoundCode);
    }

    // ---------- IAccountLookup ----------

    [Fact]
    public async Task Lookup_FindByIdAsync_ShouldReturnAccountData()
    {
        using var context = CreateContext();
        var service = new AccountService(context);
        IAccountLookup lookup = service;

        var account = await CreateOkAsync(
            service, Request("A1", "Cash", systemKey: SystemAccountKeys.Cash));

        var found = await lookup.FindByIdAsync(account.Id);

        Assert.NotNull(found);
        Assert.Equal(account.Id, found.Id);
        Assert.Equal("A1", found.Code);
        Assert.Equal("Cash", found.Name);
        Assert.Equal(SystemAccountKeys.Cash, found.SystemKey);
        Assert.True(found.IsActive);
        Assert.True(found.IsPostable);
    }

    [Fact]
    public async Task Lookup_FindByIdAsync_WhenUnknown_ShouldReturnNull()
    {
        using var context = CreateContext();
        IAccountLookup lookup = new AccountService(context);

        Assert.Null(await lookup.FindByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Lookup_FindBySystemKeyAsync_ShouldReturnAccountData()
    {
        using var context = CreateContext();
        var service = new AccountService(context);
        IAccountLookup lookup = service;

        var account = await CreateOkAsync(
            service, Request("A1", systemKey: SystemAccountKeys.Bank));

        var found = await lookup.FindBySystemKeyAsync(SystemAccountKeys.Bank);

        Assert.NotNull(found);
        Assert.Equal(account.Id, found.Id);
    }

    [Fact]
    public async Task Lookup_FindBySystemKeyAsync_WhenUnknownOrBlank_ShouldReturnNull()
    {
        using var context = CreateContext();
        IAccountLookup lookup = new AccountService(context);

        Assert.Null(await lookup.FindBySystemKeyAsync(SystemAccountKeys.Cash));
        Assert.Null(await lookup.FindBySystemKeyAsync("   "));
    }

    [Fact]
    public async Task Lookup_ShouldReturnInactiveAccountWithFlag()
    {
        using var context = CreateContext();
        var service = new AccountService(context);
        IAccountLookup lookup = service;

        var account = await CreateOkAsync(service, Request("A1"));
        await service.ChangeStatusAsync(account.Id, false);

        var found = await lookup.FindByIdAsync(account.Id);

        Assert.NotNull(found);
        Assert.False(found.IsActive);
    }

    // ---------- Helpers ----------

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new StoreXDbContext(options);
    }

    private static CreateAccountRequest Request(
        string code,
        string name = "Test Account",
        string? type = "Asset",
        bool isPostable = true,
        Guid? parentId = null,
        string? systemKey = null)
    {
        return new CreateAccountRequest(
            code, name, type, isPostable, parentId, systemKey);
    }

    private static async Task<AccountResponse> CreateOkAsync(
        AccountService service,
        CreateAccountRequest request)
    {
        var result = await service.CreateAsync(request);

        Assert.True(result.IsSuccess, result.Error.Description);

        return result.Value!;
    }

    private static Task<AccountResponse> CreateGroupAsync(
        AccountService service,
        string code,
        string type = "Asset")
    {
        return CreateOkAsync(
            service,
            Request(code, "Group " + code, type, isPostable: false));
    }

    private static void AssertFailure(
        Result<AccountResponse> result,
        string expectedCode)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(expectedCode, result.Error.Code);
    }
}
