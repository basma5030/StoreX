using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class AccountingPeriodServiceTests
{
    private static readonly DateTime FixedNow =
        new(2026, 3, 15, 10, 30, 0, DateTimeKind.Utc);

    private static readonly Guid FixedUserId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");

    // ---------- Create ----------

    [Fact]
    public async Task CreateAsync_WithValidRequest_ShouldCreateOpenPeriod()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.CreateAsync(
            Request("  January 2026  ", "2026-01-01", "2026-01-31"));

        Assert.True(result.IsSuccess);
        Assert.NotEqual(Guid.Empty, result.Value!.Id);
        Assert.Equal("January 2026", result.Value.Name);
        Assert.Equal(new DateOnly(2026, 1, 1), result.Value.StartDate);
        Assert.Equal(new DateOnly(2026, 1, 31), result.Value.EndDate);
        Assert.Equal("Open", result.Value.Status);
        Assert.Null(result.Value.ClosedAtUtc);
        Assert.Null(result.Value.ClosedBy);
    }

    [Fact]
    public async Task CreateAsync_WithBlankName_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.CreateAsync(
            Request("   ", "2026-01-01", "2026-01-31"));

        AssertFailure(result, AccountingPeriodErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithMissingStartDate_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.CreateAsync(
            new CreateAccountingPeriodRequest(
                "P", null, new DateOnly(2026, 1, 31)));

        AssertFailure(result, AccountingPeriodErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithMissingEndDate_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.CreateAsync(
            new CreateAccountingPeriodRequest(
                "P", new DateOnly(2026, 1, 1), null));

        AssertFailure(result, AccountingPeriodErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithStartAfterEnd_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.CreateAsync(
            Request("P", "2026-02-01", "2026-01-01"));

        AssertFailure(result, AccountingPeriodErrors.ValidationCode);
    }

    [Fact]
    public async Task CreateAsync_WithSingleDayPeriod_ShouldSucceed()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.CreateAsync(
            Request("One day", "2026-01-01", "2026-01-01"));

        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData("2025-12-15", "2026-01-01")] // touches the first day
    [InlineData("2026-01-31", "2026-02-15")] // touches the last day
    [InlineData("2026-01-10", "2026-01-20")] // inside
    [InlineData("2025-12-01", "2026-02-28")] // covers it
    [InlineData("2026-01-01", "2026-01-31")] // identical
    public async Task CreateAsync_WithOverlappingPeriod_ShouldFail(
        string start,
        string end)
    {
        using var context = CreateContext();
        var service = CreateService(context);

        await CreateOkAsync(service, Request("January", "2026-01-01", "2026-01-31"));

        var result = await service.CreateAsync(Request("Other", start, end));

        AssertFailure(result, AccountingPeriodErrors.OverlapCode);
    }

    [Fact]
    public async Task CreateAsync_WithAdjacentPeriod_ShouldSucceed()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        await CreateOkAsync(service, Request("January", "2026-01-01", "2026-01-31"));

        var result = await service.CreateAsync(
            Request("February", "2026-02-01", "2026-02-28"));

        Assert.True(result.IsSuccess);
    }

    // ---------- Read ----------

    [Fact]
    public async Task GetByIdAsync_WithExistingPeriod_ShouldReturnIt()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var created = await CreateOkAsync(
            service, Request("January", "2026-01-01", "2026-01-31"));

        var result = await service.GetByIdAsync(created.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(created.Id, result.Value!.Id);
    }

    [Fact]
    public async Task GetByIdAsync_WithUnknownId_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.GetByIdAsync(Guid.NewGuid());

        AssertFailure(result, AccountingPeriodErrors.NotFoundCode);
    }

    [Fact]
    public async Task GetAllAsync_ShouldOrderByStartDateAndPage()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        await CreateOkAsync(service, Request("March", "2026-03-01", "2026-03-31"));
        await CreateOkAsync(service, Request("January", "2026-01-01", "2026-01-31"));
        await CreateOkAsync(service, Request("February", "2026-02-01", "2026-02-28"));

        var page = await service.GetAllAsync(
            new PagedRequest { PageNumber = 1, PageSize = 2 });

        Assert.Equal(3, page.TotalCount);
        Assert.Equal(2, page.Items.Count);
        Assert.Equal("January", page.Items[0].Name);
        Assert.Equal("February", page.Items[1].Name);
    }

    // ---------- Update ----------

    [Fact]
    public async Task UpdateAsync_WithValidRequest_ShouldChangeDetails()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var created = await CreateOkAsync(
            service, Request("January", "2026-01-01", "2026-01-31"));

        var result = await service.UpdateAsync(
            created.Id,
            new UpdateAccountingPeriodRequest(
                "Jan 2026",
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 1, 30)));

        Assert.True(result.IsSuccess);
        Assert.Equal("Jan 2026", result.Value!.Name);
        Assert.Equal(new DateOnly(2026, 1, 30), result.Value.EndDate);
    }

    [Fact]
    public async Task UpdateAsync_WithUnknownId_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.UpdateAsync(
            Guid.NewGuid(),
            new UpdateAccountingPeriodRequest(
                "P", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)));

        AssertFailure(result, AccountingPeriodErrors.NotFoundCode);
    }

    [Fact]
    public async Task UpdateAsync_OnClosedPeriod_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var created = await CreateOkAsync(
            service, Request("January", "2026-01-01", "2026-01-31"));

        await service.CloseAsync(created.Id);

        var result = await service.UpdateAsync(
            created.Id,
            new UpdateAccountingPeriodRequest(
                "Changed", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)));

        AssertFailure(result, AccountingPeriodErrors.AlreadyClosedCode);
    }

    [Fact]
    public async Task UpdateAsync_OverlappingAnotherPeriod_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        await CreateOkAsync(service, Request("January", "2026-01-01", "2026-01-31"));

        var february = await CreateOkAsync(
            service, Request("February", "2026-02-01", "2026-02-28"));

        var result = await service.UpdateAsync(
            february.Id,
            new UpdateAccountingPeriodRequest(
                "February", new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28)));

        AssertFailure(result, AccountingPeriodErrors.OverlapCode);
    }

    [Fact]
    public async Task UpdateAsync_KeepingItsOwnRange_ShouldNotOverlapWithItself()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var created = await CreateOkAsync(
            service, Request("January", "2026-01-01", "2026-01-31"));

        var result = await service.UpdateAsync(
            created.Id,
            new UpdateAccountingPeriodRequest(
                "Renamed", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)));

        Assert.True(result.IsSuccess);
        Assert.Equal("Renamed", result.Value!.Name);
    }

    [Fact]
    public async Task UpdateAsync_WithBlankName_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var created = await CreateOkAsync(
            service, Request("January", "2026-01-01", "2026-01-31"));

        var result = await service.UpdateAsync(
            created.Id,
            new UpdateAccountingPeriodRequest(
                " ", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)));

        AssertFailure(result, AccountingPeriodErrors.ValidationCode);
    }

    // ---------- Close ----------

    [Fact]
    public async Task CloseAsync_ShouldCloseAndRecordTimeAndUser()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var created = await CreateOkAsync(
            service, Request("January", "2026-01-01", "2026-01-31"));

        var result = await service.CloseAsync(created.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal("Closed", result.Value!.Status);
        Assert.Equal(FixedNow, result.Value.ClosedAtUtc);
        Assert.Equal(FixedUserId.ToString(), result.Value.ClosedBy);
    }

    [Fact]
    public async Task CloseAsync_OnClosedPeriod_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var created = await CreateOkAsync(
            service, Request("January", "2026-01-01", "2026-01-31"));

        await service.CloseAsync(created.Id);

        var result = await service.CloseAsync(created.Id);

        AssertFailure(result, AccountingPeriodErrors.AlreadyClosedCode);
    }

    [Fact]
    public async Task CloseAsync_WithUnknownId_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.CloseAsync(Guid.NewGuid());

        AssertFailure(result, AccountingPeriodErrors.NotFoundCode);
    }

    // ---------- Reopen ----------

    [Fact]
    public async Task ReopenAsync_ShouldOpenAndClearClosingInfo()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var created = await CreateOkAsync(
            service, Request("January", "2026-01-01", "2026-01-31"));

        await service.CloseAsync(created.Id);

        var result = await service.ReopenAsync(created.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal("Open", result.Value!.Status);
        Assert.Null(result.Value.ClosedAtUtc);
        Assert.Null(result.Value.ClosedBy);
    }

    [Fact]
    public async Task ReopenAsync_OnOpenPeriod_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var created = await CreateOkAsync(
            service, Request("January", "2026-01-01", "2026-01-31"));

        var result = await service.ReopenAsync(created.Id);

        AssertFailure(result, AccountingPeriodErrors.AlreadyOpenCode);
    }

    [Fact]
    public async Task ReopenAsync_WithUnknownId_ShouldFail()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.ReopenAsync(Guid.NewGuid());

        AssertFailure(result, AccountingPeriodErrors.NotFoundCode);
    }

    // ---------- Lookup by date ----------

    [Fact]
    public async Task FindByDateAsync_InsidePeriod_ShouldReturnIt()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var created = await CreateOkAsync(
            service, Request("January", "2026-01-01", "2026-01-31"));

        var found = await service.FindByDateAsync(new DateOnly(2026, 1, 15));

        Assert.NotNull(found);
        Assert.Equal(created.Id, found.Id);
        Assert.True(found.IsOpen);
    }

    [Fact]
    public async Task FindByDateAsync_OnFirstAndLastDay_ShouldReturnIt()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        await CreateOkAsync(service, Request("January", "2026-01-01", "2026-01-31"));

        Assert.NotNull(await service.FindByDateAsync(new DateOnly(2026, 1, 1)));
        Assert.NotNull(await service.FindByDateAsync(new DateOnly(2026, 1, 31)));
    }

    [Fact]
    public async Task FindByDateAsync_OutsideAnyPeriod_ShouldReturnNull()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        await CreateOkAsync(service, Request("January", "2026-01-01", "2026-01-31"));

        var found = await service.FindByDateAsync(new DateOnly(2026, 2, 1));

        Assert.Null(found);
    }

    [Fact]
    public async Task FindByDateAsync_InClosedPeriod_ShouldReportItAsNotOpen()
    {
        using var context = CreateContext();
        var service = CreateService(context);

        var created = await CreateOkAsync(
            service, Request("January", "2026-01-01", "2026-01-31"));

        await service.CloseAsync(created.Id);

        var found = await service.FindByDateAsync(new DateOnly(2026, 1, 15));

        Assert.NotNull(found);
        Assert.False(found.IsOpen);
    }

    // ---------- Helpers ----------

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new StoreXDbContext(options);
    }

    private static AccountingPeriodService CreateService(StoreXDbContext context)
    {
        return new AccountingPeriodService(
            context,
            new FixedClock(FixedNow),
            new FixedCurrentUser(FixedUserId));
    }

    private static CreateAccountingPeriodRequest Request(
        string name,
        string start,
        string end)
    {
        return new CreateAccountingPeriodRequest(
            name,
            DateOnly.Parse(start),
            DateOnly.Parse(end));
    }

    private static async Task<AccountingPeriodResponse> CreateOkAsync(
        AccountingPeriodService service,
        CreateAccountingPeriodRequest request)
    {
        var result = await service.CreateAsync(request);

        Assert.True(result.IsSuccess, result.Error.Description);

        return result.Value!;
    }

    private static void AssertFailure(
        Result<AccountingPeriodResponse> result,
        string expectedCode)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(expectedCode, result.Error.Code);
    }

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTime utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTime UtcNow { get; }
    }

    private sealed class FixedCurrentUser : ICurrentUser
    {
        public FixedCurrentUser(Guid userId)
        {
            UserId = userId;
        }

        public Guid? UserId { get; }

        public Guid? BranchId => null;
    }
}
