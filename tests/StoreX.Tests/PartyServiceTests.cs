using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Parties.Application;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Parties.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class PartyServiceTests
{
    // ---------- Create ----------

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task CreateAsync_WithValidRequest_ShouldNormalizeAndSave(
        PartyType type)
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var result = await service.CreateAsync(
            type,
            new CreatePartyRequest(
                " c-001 ", " Ahmed Store ", "0100000000",
                "ahmed@example.com", "Cairo", "TAX-1", 500m, "VIP"));

        Assert.True(result.IsSuccess);

        var response = result.Value!;
        Assert.Equal(type, response.PartyType);
        Assert.NotEqual(Guid.Empty, response.Id);
        Assert.Equal("C-001", response.Code);
        Assert.Equal("Ahmed Store", response.Name);
        Assert.Equal(500m, response.CreditLimit);
        Assert.True(response.IsActive);
        Assert.False(response.IsArchived);

        var saved = await service.GetByIdAsync(type, response.Id);
        Assert.True(saved.IsSuccess);
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task CreateAsync_WithBlankCode_ShouldReturnValidationError(
        PartyType type)
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var result = await service.CreateAsync(type, Request("   "));

        AssertFailure(result, PartyErrors.ValidationCode);
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task CreateAsync_WithBlankName_ShouldReturnValidationError(
        PartyType type)
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var result = await service.CreateAsync(
            type, Request("C-001", name: "  "));

        AssertFailure(result, PartyErrors.ValidationCode);
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task CreateAsync_WithDuplicateCode_ShouldReturnDuplicateError(
        PartyType type)
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        await CreateOkAsync(service, type, "C-001");

        var result = await service.CreateAsync(type, Request("c-001"));

        AssertFailure(result, PartyErrors.DuplicateCodeCode);
    }

    [Fact]
    public async Task CreateAsync_SameCodeForCustomerAndSupplier_ShouldBeAllowed()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        await CreateOkAsync(service, PartyType.Customer, "P-001");

        var result = await service.CreateAsync(
            PartyType.Supplier, Request("P-001"));

        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task CreateAsync_WithInvalidEmail_ShouldReturnValidationError(
        PartyType type)
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var result = await service.CreateAsync(
            type, Request("C-001", email: "not-an-email"));

        AssertFailure(result, PartyErrors.ValidationCode);
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task CreateAsync_WithNegativeCreditLimit_ShouldReturnValidationError(
        PartyType type)
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var result = await service.CreateAsync(
            type, Request("C-001", creditLimit: -5m));

        AssertFailure(result, PartyErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithUndefinedPartyType_ShouldThrow()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => service.CreateAsync((PartyType)99, Request("C-001")));
    }

    // ---------- GetById ----------

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task GetByIdAsync_WithExistingParty_ShouldReturnIt(
        PartyType type)
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var created = await CreateOkAsync(service, type, "C-001");

        var result = await service.GetByIdAsync(type, created.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(created.Id, result.Value!.Id);
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task GetByIdAsync_WithUnknownId_ShouldReturnNotFound(
        PartyType type)
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var result = await service.GetByIdAsync(type, Guid.NewGuid());

        AssertFailure(result, PartyErrors.NotFoundCode);
    }

    [Fact]
    public async Task GetByIdAsync_WithTheOtherPartyType_ShouldReturnNotFound()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var customer = await CreateOkAsync(service, PartyType.Customer, "C-001");

        var result = await service.GetByIdAsync(PartyType.Supplier, customer.Id);

        AssertFailure(result, PartyErrors.NotFoundCode);
    }

    // ---------- GetAll ----------

    [Fact]
    public async Task GetAllAsync_ShouldOrderByCode()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        await CreateOkAsync(service, PartyType.Customer, "C-B");
        await CreateOkAsync(service, PartyType.Customer, "C-A");
        await CreateOkAsync(service, PartyType.Customer, "C-C");

        var page = await service.GetAllAsync(
            PartyType.Customer, new PagedRequest());

        Assert.Equal(
            new[] { "C-A", "C-B", "C-C" },
            page.Items.Select(item => item.Code).ToArray());
    }

    [Fact]
    public async Task GetAllAsync_ShouldHideArchivedUnlessRequested()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        await CreateOkAsync(service, PartyType.Customer, "C-001");
        var archived = await CreateOkAsync(service, PartyType.Customer, "C-002");
        await service.ArchiveAsync(PartyType.Customer, archived.Id);

        var visible = await service.GetAllAsync(
            PartyType.Customer, new PagedRequest());

        var all = await service.GetAllAsync(
            PartyType.Customer, new PagedRequest(), includeArchived: true);

        Assert.Single(visible.Items);
        Assert.Equal(2, all.TotalCount);
    }

    [Fact]
    public async Task GetAllAsync_SearchByName_ShouldFilter()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        await SeedSearchDataAsync(service);

        var page = await service.GetAllAsync(
            PartyType.Customer, new PagedRequest(), search: "Mona");

        var item = Assert.Single(page.Items);
        Assert.Equal("C-002", item.Code);
    }

    [Fact]
    public async Task GetAllAsync_SearchByCode_ShouldFilterIgnoringCase()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        await SeedSearchDataAsync(service);

        var page = await service.GetAllAsync(
            PartyType.Customer, new PagedRequest(), search: "c-002");

        var item = Assert.Single(page.Items);
        Assert.Equal("C-002", item.Code);
    }

    [Fact]
    public async Task GetAllAsync_SearchByPhone_ShouldFilter()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        await SeedSearchDataAsync(service);

        var page = await service.GetAllAsync(
            PartyType.Customer, new PagedRequest(), search: "0122");

        var item = Assert.Single(page.Items);
        Assert.Equal("C-002", item.Code);
    }

    [Fact]
    public async Task GetAllAsync_FilterByIsActive_ShouldFilter()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        await CreateOkAsync(service, PartyType.Customer, "C-001");
        var inactive = await CreateOkAsync(service, PartyType.Customer, "C-002");
        await service.ChangeStatusAsync(PartyType.Customer, inactive.Id, false);

        var active = await service.GetAllAsync(
            PartyType.Customer, new PagedRequest(), isActive: true);

        var notActive = await service.GetAllAsync(
            PartyType.Customer, new PagedRequest(), isActive: false);

        Assert.Equal("C-001", Assert.Single(active.Items).Code);
        Assert.Equal("C-002", Assert.Single(notActive.Items).Code);
    }

    [Fact]
    public async Task GetAllAsync_ShouldPage()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        for (var i = 1; i <= 5; i++)
            await CreateOkAsync(service, PartyType.Supplier, $"S-{i}");

        var page = await service.GetAllAsync(
            PartyType.Supplier,
            new PagedRequest { PageNumber = 2, PageSize = 2 });

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(5, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal("S-3", page.Items[0].Code);
    }

    [Fact]
    public async Task GetAllAsync_ShouldReturnOnlyTheRequestedType()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        await CreateOkAsync(service, PartyType.Customer, "C-001");
        await CreateOkAsync(service, PartyType.Supplier, "S-001");

        var customers = await service.GetAllAsync(
            PartyType.Customer, new PagedRequest());

        var item = Assert.Single(customers.Items);
        Assert.Equal(PartyType.Customer, item.PartyType);
    }

    // ---------- Update ----------

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task UpdateAsync_ShouldChangeFieldsAndKeepCode(PartyType type)
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var created = await CreateOkAsync(service, type, "P-001");

        var result = await service.UpdateAsync(
            type,
            created.Id,
            new UpdatePartyRequest(
                " New Name ", "0111", "new@mail.com", "Alex", "TAX-9", 250m, "Note"));

        Assert.True(result.IsSuccess);

        var response = result.Value!;
        Assert.Equal("P-001", response.Code);
        Assert.Equal("New Name", response.Name);
        Assert.Equal("0111", response.Phone);
        Assert.Equal("new@mail.com", response.Email);
        Assert.Equal(250m, response.CreditLimit);
    }

    [Fact]
    public async Task UpdateAsync_WithUnknownId_ShouldReturnNotFound()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var result = await service.UpdateAsync(
            PartyType.Customer,
            Guid.NewGuid(),
            new UpdatePartyRequest("Name"));

        AssertFailure(result, PartyErrors.NotFoundCode);
    }

    [Fact]
    public async Task UpdateAsync_WithArchivedParty_ShouldReturnArchivedError()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var created = await CreateOkAsync(service, PartyType.Customer, "C-001");
        await service.ArchiveAsync(PartyType.Customer, created.Id);

        var result = await service.UpdateAsync(
            PartyType.Customer, created.Id, new UpdatePartyRequest("Other"));

        AssertFailure(result, PartyErrors.ArchivedCode);
    }

    [Fact]
    public async Task UpdateAsync_WithBlankName_ShouldReturnValidationError()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var created = await CreateOkAsync(service, PartyType.Customer, "C-001");

        var result = await service.UpdateAsync(
            PartyType.Customer, created.Id, new UpdatePartyRequest("  "));

        AssertFailure(result, PartyErrors.ValidationCode);
    }

    [Fact]
    public async Task UpdateAsync_WithInvalidValue_ShouldChangeNothing()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var created = await CreateOkAsync(service, PartyType.Customer, "C-001");

        var result = await service.UpdateAsync(
            PartyType.Customer,
            created.Id,
            new UpdatePartyRequest("Changed", Email: "not-an-email"));

        AssertFailure(result, PartyErrors.ValidationCode);

        var saved = await service.GetByIdAsync(PartyType.Customer, created.Id);
        Assert.Equal("Ahmed Store", saved.Value!.Name);
    }

    // ---------- ChangeStatus ----------

    [Fact]
    public async Task ChangeStatusAsync_ShouldDeactivateAndReactivate()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var created = await CreateOkAsync(service, PartyType.Customer, "C-001");

        var off = await service.ChangeStatusAsync(
            PartyType.Customer, created.Id, false);

        Assert.False(off.Value!.IsActive);

        var on = await service.ChangeStatusAsync(
            PartyType.Customer, created.Id, true);

        Assert.True(on.Value!.IsActive);
    }

    [Fact]
    public async Task ChangeStatusAsync_WithArchivedParty_ShouldReturnArchivedError()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var created = await CreateOkAsync(service, PartyType.Supplier, "S-001");
        await service.ArchiveAsync(PartyType.Supplier, created.Id);

        var result = await service.ChangeStatusAsync(
            PartyType.Supplier, created.Id, false);

        AssertFailure(result, PartyErrors.ArchivedCode);
    }

    [Fact]
    public async Task ChangeStatusAsync_WithUnknownId_ShouldReturnNotFound()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var result = await service.ChangeStatusAsync(
            PartyType.Customer, Guid.NewGuid(), false);

        AssertFailure(result, PartyErrors.NotFoundCode);
    }

    // ---------- Archive / Restore ----------

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task ArchiveAsync_ShouldArchiveButKeepTheParty(PartyType type)
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var created = await CreateOkAsync(service, type, "P-001");

        var result = await service.ArchiveAsync(type, created.Id);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.IsArchived);

        var saved = await service.GetByIdAsync(type, created.Id);
        Assert.True(saved.IsSuccess);
        Assert.True(saved.Value!.IsArchived);
    }

    [Fact]
    public async Task ArchiveAsync_WhenAlreadyArchived_ShouldReturnError()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var created = await CreateOkAsync(service, PartyType.Customer, "C-001");
        await service.ArchiveAsync(PartyType.Customer, created.Id);

        var result = await service.ArchiveAsync(PartyType.Customer, created.Id);

        AssertFailure(result, PartyErrors.AlreadyArchivedCode);
    }

    [Fact]
    public async Task ArchiveAsync_WithUnknownId_ShouldReturnNotFound()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var result = await service.ArchiveAsync(
            PartyType.Customer, Guid.NewGuid());

        AssertFailure(result, PartyErrors.NotFoundCode);
    }

    [Fact]
    public async Task RestoreAsync_ShouldRestoreArchivedParty()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var created = await CreateOkAsync(service, PartyType.Customer, "C-001");
        await service.ArchiveAsync(PartyType.Customer, created.Id);

        var result = await service.RestoreAsync(PartyType.Customer, created.Id);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.IsArchived);
    }

    [Fact]
    public async Task RestoreAsync_WhenNotArchived_ShouldReturnError()
    {
        using var context = CreateContext();
        var service = new PartyService(context);

        var created = await CreateOkAsync(service, PartyType.Customer, "C-001");

        var result = await service.RestoreAsync(PartyType.Customer, created.Id);

        AssertFailure(result, PartyErrors.NotArchivedCode);
    }

    // ---------- Helpers ----------

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new StoreXDbContext(options);
    }

    private static CreatePartyRequest Request(
        string? code,
        string? name = "Ahmed Store",
        string? phone = null,
        string? email = null,
        decimal creditLimit = 0m)
    {
        return new CreatePartyRequest(
            code, name, phone, email, null, null, creditLimit, null);
    }

    private static async Task<PartyResponse> CreateOkAsync(
        IPartyService service,
        PartyType type,
        string code,
        string name = "Ahmed Store",
        string? phone = null)
    {
        var result = await service.CreateAsync(
            type, Request(code, name, phone));

        Assert.True(result.IsSuccess, result.Error.Description);

        return result.Value!;
    }

    private static async Task SeedSearchDataAsync(IPartyService service)
    {
        await CreateOkAsync(
            service, PartyType.Customer, "C-001", "Ahmed Store", "0100");

        await CreateOkAsync(
            service, PartyType.Customer, "C-002", "Mona Market", "0122");
    }

    private static void AssertFailure(Result<PartyResponse> result, string code)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(code, result.Error.Code);
    }
}
