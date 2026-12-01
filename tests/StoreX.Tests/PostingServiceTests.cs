using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class PostingServiceTests
{
    private static readonly Guid BranchId = Guid.NewGuid();

    // "Today" for every test: 10 Feb 2026.
    private static readonly DateTime Now =
        new(2026, 2, 10, 12, 0, 0, DateTimeKind.Utc);

    private static readonly DateOnly JanuaryDate = new(2026, 1, 15);

    // ---------- Post: success ----------

    [Fact]
    public async Task PostAsync_ValidRequest_ShouldAddEntryWithoutSaving()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var result = await service.PostAsync(
            Request(data, JanuaryDate, "Sales", Guid.NewGuid(), 100m));

        Assert.True(result.IsSuccess, result.Error.Description);

        var tracked = Assert.Single(
            context.ChangeTracker.Entries<JournalEntry>());

        Assert.Equal(EntityState.Added, tracked.State);
        Assert.Equal(result.Value, tracked.Entity.Id);

        // Nothing reached the database: the caller owns SaveChanges.
        Assert.Equal(
            0,
            await context.JournalEntries.AsNoTracking().CountAsync());
    }

    [Fact]
    public async Task PostAsync_AfterCallerSaves_ShouldPersistEntryAndLines()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);
        var sourceId = Guid.NewGuid();

        var result = await service.PostAsync(
            Request(data, JanuaryDate, "Sales", sourceId, 250.50m));

        await context.SaveChangesAsync();

        var saved = await context.JournalEntries
            .AsNoTracking()
            .Include(entry => entry.Lines)
            .SingleAsync(entry => entry.Id == result.Value);

        Assert.Equal(BranchId, saved.BranchId);
        Assert.Equal(JanuaryDate, saved.EntryDate);
        Assert.Equal(data.January.Id, saved.AccountingPeriodId);
        Assert.Equal("Sales", saved.SourceType);
        Assert.Equal(sourceId, saved.SourceId);
        Assert.Equal(2, saved.Lines.Count);
        Assert.Equal(250.50m, saved.TotalDebit);
        Assert.Equal(250.50m, saved.TotalCredit);
        Assert.Null(saved.ReversalOfEntryId);
    }

    [Fact]
    public async Task PostAsync_ShouldKeepPartyOnLines()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);
        var customerId = Guid.NewGuid();

        var request = new PostJournalEntryRequest(
            BranchId,
            JanuaryDate,
            "Sales",
            Guid.NewGuid(),
            "Credit sale",
            [
                Line(data.Cash.Id, 100m, 0m, PartyType.Customer, customerId, "Invoice"),
                Line(data.Sales.Id, 0m, 100m)
            ]);

        var result = await service.PostAsync(request);
        await context.SaveChangesAsync();

        var saved = await context.JournalEntries
            .AsNoTracking()
            .Include(entry => entry.Lines)
            .SingleAsync(entry => entry.Id == result.Value);

        var partyLine = saved.Lines.Single(line => line.PartyId is not null);

        Assert.Equal(PartyType.Customer, partyLine.PartyType);
        Assert.Equal(customerId, partyLine.PartyId);
        Assert.Equal("Invoice", partyLine.Description);
    }

    [Theory]
    [InlineData("2026-01-01")]
    [InlineData("2026-01-31")]
    public async Task PostAsync_OnPeriodBoundaryDates_ShouldSucceed(string date)
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var result = await service.PostAsync(
            Request(data, DateOnly.Parse(date), "Sales", Guid.NewGuid(), 10m));

        Assert.True(result.IsSuccess, result.Error.Description);
    }

    [Fact]
    public async Task PostAsync_SameSourceIdWithDifferentSourceType_ShouldSucceed()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);
        var sourceId = Guid.NewGuid();

        var first = await service.PostAsync(
            Request(data, JanuaryDate, "Sales", sourceId, 10m));
        var second = await service.PostAsync(
            Request(data, JanuaryDate, "Purchase", sourceId, 10m));

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
    }

    // ---------- Post: domain rules ----------

    [Fact]
    public async Task PostAsync_UnbalancedEntry_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var request = new PostJournalEntryRequest(
            BranchId,
            JanuaryDate,
            "Sales",
            Guid.NewGuid(),
            "Unbalanced",
            [
                Line(data.Cash.Id, 100m, 0m),
                Line(data.Sales.Id, 0m, 90m)
            ]);

        var result = await service.PostAsync(request);

        AssertFailure(result, JournalEntryErrors.ValidationCode);
    }

    [Fact]
    public async Task PostAsync_SingleLine_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var request = new PostJournalEntryRequest(
            BranchId,
            JanuaryDate,
            "Sales",
            Guid.NewGuid(),
            "One line",
            [Line(data.Cash.Id, 100m, 0m)]);

        var result = await service.PostAsync(request);

        AssertFailure(result, JournalEntryErrors.ValidationCode);
    }

    [Fact]
    public async Task PostAsync_NoLines_ShouldFail()
    {
        using var context = CreateContext();
        await SeedAsync(context);
        var service = CreateService(context);

        var request = new PostJournalEntryRequest(
            BranchId,
            JanuaryDate,
            "Sales",
            Guid.NewGuid(),
            "No lines",
            []);

        var result = await service.PostAsync(request);

        AssertFailure(result, JournalEntryErrors.ValidationCode);
    }

    [Fact]
    public async Task PostAsync_NullLines_ShouldFail()
    {
        using var context = CreateContext();
        await SeedAsync(context);
        var service = CreateService(context);

        var request = new PostJournalEntryRequest(
            BranchId,
            JanuaryDate,
            "Sales",
            Guid.NewGuid(),
            "Null lines",
            null!);

        var result = await service.PostAsync(request);

        AssertFailure(result, JournalEntryErrors.ValidationCode);
    }

    [Fact]
    public async Task PostAsync_PartyTypeWithoutPartyId_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var request = new PostJournalEntryRequest(
            BranchId,
            JanuaryDate,
            "Sales",
            Guid.NewGuid(),
            "Bad party",
            [
                Line(data.Cash.Id, 100m, 0m, PartyType.Customer, null),
                Line(data.Sales.Id, 0m, 100m)
            ]);

        var result = await service.PostAsync(request);

        AssertFailure(result, JournalEntryErrors.ValidationCode);
    }

    // ---------- Post: period ----------

    [Fact]
    public async Task PostAsync_DateWithoutPeriod_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var result = await service.PostAsync(
            Request(data, new DateOnly(2027, 6, 1), "Sales", Guid.NewGuid(), 10m));

        AssertFailure(result, JournalEntryErrors.PeriodNotFoundCode);
    }

    [Fact]
    public async Task PostAsync_ClosedPeriod_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        data.January.Close(Now, "tester");
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.PostAsync(
            Request(data, JanuaryDate, "Sales", Guid.NewGuid(), 10m));

        AssertFailure(result, JournalEntryErrors.PeriodClosedCode);
    }

    // ---------- Branch ----------

    [Fact]
    public async Task PostAsync_UnknownBranch_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(
            context, branches: new FakeBranchLookup(exists: false));

        var result = await service.PostAsync(
            Request(data, JanuaryDate, "Sales", Guid.NewGuid(), 10m));

        AssertFailure(result, JournalEntryErrors.BranchNotFoundCode);
        Assert.Empty(context.ChangeTracker.Entries<JournalEntry>());
    }

    [Fact]
    public async Task PostAsync_InactiveBranch_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(
            context, branches: new FakeBranchLookup(isActive: false));

        var result = await service.PostAsync(
            Request(data, JanuaryDate, "Sales", Guid.NewGuid(), 10m));

        AssertFailure(result, JournalEntryErrors.BranchInactiveCode);
        Assert.Empty(context.ChangeTracker.Entries<JournalEntry>());
    }

    [Fact]
    public async Task ReverseAsync_WhenBranchBecameInactive_ShouldStillSucceed()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);

        var originalId = await PostAndSaveAsync(
            context, CreateService(context), data, JanuaryDate, 100m);

        var service = CreateService(
            context, branches: new FakeBranchLookup(isActive: false));

        var result = await service.ReverseAsync(originalId, "Correction");

        Assert.True(result.IsSuccess, result.Error.Description);
    }

    // ---------- Post: accounts ----------

    [Fact]
    public async Task PostAsync_UnknownAccount_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var request = new PostJournalEntryRequest(
            BranchId,
            JanuaryDate,
            "Sales",
            Guid.NewGuid(),
            "Unknown account",
            [
                Line(data.Cash.Id, 100m, 0m),
                Line(Guid.NewGuid(), 0m, 100m)
            ]);

        var result = await service.PostAsync(request);

        AssertFailure(result, JournalEntryErrors.AccountNotFoundCode);
    }

    [Fact]
    public async Task PostAsync_InactiveAccount_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        data.Sales.SetActive(false);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.PostAsync(
            Request(data, JanuaryDate, "Sales", Guid.NewGuid(), 10m));

        AssertFailure(result, JournalEntryErrors.AccountInactiveCode);
    }

    [Fact]
    public async Task PostAsync_GroupAccount_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var group = new Account("1", "Assets", AccountType.Asset, isPostable: false);
        context.Accounts.Add(group);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var request = new PostJournalEntryRequest(
            BranchId,
            JanuaryDate,
            "Sales",
            Guid.NewGuid(),
            "Group account",
            [
                Line(group.Id, 100m, 0m),
                Line(data.Sales.Id, 0m, 100m)
            ]);

        var result = await service.PostAsync(request);

        AssertFailure(result, JournalEntryErrors.AccountNotPostableCode);
    }

    [Fact]
    public async Task PostAsync_Failure_ShouldNotAddAnythingToTheContext()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        data.Sales.SetActive(false);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        await service.PostAsync(
            Request(data, JanuaryDate, "Sales", Guid.NewGuid(), 10m));

        Assert.Empty(context.ChangeTracker.Entries<JournalEntry>());
    }

    // ---------- Post: duplicate source ----------

    [Fact]
    public async Task PostAsync_DuplicateSavedSource_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);
        var sourceId = Guid.NewGuid();

        await service.PostAsync(
            Request(data, JanuaryDate, "Sales", sourceId, 10m));
        await context.SaveChangesAsync();

        var result = await service.PostAsync(
            Request(data, JanuaryDate, "Sales", sourceId, 10m));

        AssertFailure(result, JournalEntryErrors.DuplicateSourceCode);
    }

    [Fact]
    public async Task PostAsync_DuplicateSourceNotYetSaved_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);
        var sourceId = Guid.NewGuid();

        var first = await service.PostAsync(
            Request(data, JanuaryDate, "Sales", sourceId, 10m));

        // Same unit of work: the first entry is only tracked, not saved.
        var second = await service.PostAsync(
            Request(data, JanuaryDate, "Sales", sourceId, 10m));

        Assert.True(first.IsSuccess);
        AssertFailure(second, JournalEntryErrors.DuplicateSourceCode);
    }

    [Fact]
    public async Task PostAsync_DuplicateSourceWithPaddedSourceType_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);
        var sourceId = Guid.NewGuid();

        await service.PostAsync(
            Request(data, JanuaryDate, "Sales", sourceId, 10m));
        await context.SaveChangesAsync();

        var result = await service.PostAsync(
            Request(data, JanuaryDate, "  Sales  ", sourceId, 10m));

        AssertFailure(result, JournalEntryErrors.DuplicateSourceCode);
    }     // ---------- Reverse: success ----------

    [Fact]
    public async Task ReverseAsync_ShouldCreateSwappedEntryDatedToday()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var originalId = await PostAndSaveAsync(
            context, service, data, JanuaryDate, 100m);

        var result = await service.ReverseAsync(originalId, "  Wrong amount  ");

        Assert.True(result.IsSuccess, result.Error.Description);
        await context.SaveChangesAsync();

        var reversal = await context.JournalEntries
            .AsNoTracking()
            .Include(entry => entry.Lines)
            .SingleAsync(entry => entry.Id == result.Value);

        Assert.Equal(originalId, reversal.ReversalOfEntryId);
        Assert.Equal("Wrong amount", reversal.ReversalReason);
        Assert.Equal(PostingService.ReversalSourceType, reversal.SourceType);
        Assert.Equal(originalId, reversal.SourceId);
        Assert.Equal(new DateOnly(2026, 2, 10), reversal.EntryDate);
        Assert.Equal(data.February.Id, reversal.AccountingPeriodId);
        Assert.Equal(BranchId, reversal.BranchId);
        Assert.Equal(100m, reversal.TotalDebit);
        Assert.Equal(100m, reversal.TotalCredit);

        // Original: Cash debit 100 / Sales credit 100. Reversal is swapped.
        var cashLine = reversal.Lines.Single(line => line.AccountId == data.Cash.Id);
        var salesLine = reversal.Lines.Single(line => line.AccountId == data.Sales.Id);

        Assert.Equal(0m, cashLine.Debit);
        Assert.Equal(100m, cashLine.Credit);
        Assert.Equal(100m, salesLine.Debit);
        Assert.Equal(0m, salesLine.Credit);
    }

    [Fact]
    public async Task ReverseAsync_ShouldKeepPartyAndLineDescription()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);
        var supplierId = Guid.NewGuid();

        var posted = await service.PostAsync(new PostJournalEntryRequest(
            BranchId,
            JanuaryDate,
            "Purchase",
            Guid.NewGuid(),
            "Credit purchase",
            [
                Line(data.Sales.Id, 80m, 0m),
                Line(data.Cash.Id, 0m, 80m, PartyType.Supplier, supplierId, "Bill 7")
            ]));
        await context.SaveChangesAsync();

        var result = await service.ReverseAsync(posted.Value, "Cancelled");
        await context.SaveChangesAsync();

        var reversal = await context.JournalEntries
            .AsNoTracking()
            .Include(entry => entry.Lines)
            .SingleAsync(entry => entry.Id == result.Value);

        var partyLine = reversal.Lines.Single(line => line.PartyId is not null);

        Assert.Equal(PartyType.Supplier, partyLine.PartyType);
        Assert.Equal(supplierId, partyLine.PartyId);
        Assert.Equal("Bill 7", partyLine.Description);
        Assert.Equal(80m, partyLine.Debit);
        Assert.Equal(0m, partyLine.Credit);
        Assert.Equal("Reversal of: Credit purchase", reversal.Description);
    }

    [Fact]
    public async Task ReverseAsync_ShouldNotSaveByItself()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var originalId = await PostAndSaveAsync(
            context, service, data, JanuaryDate, 100m);

        await service.ReverseAsync(originalId, "Wrong amount");

        Assert.Equal(
            1,
            await context.JournalEntries.AsNoTracking().CountAsync());
        Assert.Contains(
            context.ChangeTracker.Entries<JournalEntry>(),
            entry => entry.State == EntityState.Added);
    }

    [Fact]
    public async Task ReverseAsync_WhenOriginalPeriodIsClosed_ShouldStillSucceedInOpenPeriod()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var originalId = await PostAndSaveAsync(
            context, service, data, JanuaryDate, 100m);

        data.January.Close(Now, "tester");
        await context.SaveChangesAsync();

        var result = await service.ReverseAsync(originalId, "Correction");

        Assert.True(result.IsSuccess, result.Error.Description);
    }

    [Fact]
    public async Task ReverseAsync_WhenAccountBecameInactive_ShouldStillSucceed()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var originalId = await PostAndSaveAsync(
            context, service, data, JanuaryDate, 100m);

        data.Cash.SetActive(false);
        await context.SaveChangesAsync();

        var result = await service.ReverseAsync(originalId, "Correction");

        Assert.True(result.IsSuccess, result.Error.Description);
    }

    [Fact]
    public async Task ReverseAsync_WithMaxLengthDescription_ShouldTruncateReversalDescription()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var posted = await service.PostAsync(new PostJournalEntryRequest(
            BranchId,
            JanuaryDate,
            "Manual",
            Guid.NewGuid(),
            new string('x', JournalEntry.DescriptionMaxLength),
            [
                Line(data.Cash.Id, 10m, 0m),
                Line(data.Sales.Id, 0m, 10m)
            ]));
        await context.SaveChangesAsync();

        var result = await service.ReverseAsync(posted.Value, "Correction");
        await context.SaveChangesAsync();

        var reversal = await context.JournalEntries
            .AsNoTracking()
            .SingleAsync(entry => entry.Id == result.Value);

        Assert.Equal(JournalEntry.DescriptionMaxLength, reversal.Description.Length);
        Assert.StartsWith("Reversal of: ", reversal.Description);
    }

    // ---------- Reverse: rejections ----------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task ReverseAsync_BlankReason_ShouldFail(string? reason)
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var originalId = await PostAndSaveAsync(
            context, service, data, JanuaryDate, 100m);

        var result = await service.ReverseAsync(originalId, reason!);

        AssertFailure(result, JournalEntryErrors.ValidationCode);
    }

    [Fact]
    public async Task ReverseAsync_TooLongReason_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var originalId = await PostAndSaveAsync(
            context, service, data, JanuaryDate, 100m);

        var result = await service.ReverseAsync(
            originalId,
            new string('r', JournalEntry.ReversalReasonMaxLength + 1));

        AssertFailure(result, JournalEntryErrors.ValidationCode);
    }

    [Fact]
    public async Task ReverseAsync_UnknownEntry_ShouldFail()
    {
        using var context = CreateContext();
        await SeedAsync(context);
        var service = CreateService(context);

        var result = await service.ReverseAsync(Guid.NewGuid(), "Reason");

        AssertFailure(result, JournalEntryErrors.NotFoundCode);
    }

    [Fact]
    public async Task ReverseAsync_OfAReversal_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var originalId = await PostAndSaveAsync(
            context, service, data, JanuaryDate, 100m);

        var reversal = await service.ReverseAsync(originalId, "First");
        await context.SaveChangesAsync();

        var result = await service.ReverseAsync(reversal.Value, "Second");

        AssertFailure(result, JournalEntryErrors.CannotReverseReversalCode);
    }

    [Fact]
    public async Task ReverseAsync_SecondTimeAfterSave_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var originalId = await PostAndSaveAsync(
            context, service, data, JanuaryDate, 100m);

        await service.ReverseAsync(originalId, "First");
        await context.SaveChangesAsync();

        var result = await service.ReverseAsync(originalId, "Again");

        AssertFailure(result, JournalEntryErrors.AlreadyReversedCode);
    }

    [Fact]
    public async Task ReverseAsync_SecondTimeBeforeSave_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var originalId = await PostAndSaveAsync(
            context, service, data, JanuaryDate, 100m);

        var first = await service.ReverseAsync(originalId, "First");
        var second = await service.ReverseAsync(originalId, "Again");

        Assert.True(first.IsSuccess);
        AssertFailure(second, JournalEntryErrors.AlreadyReversedCode);
    }

    [Fact]
    public async Task ReverseAsync_WhenTodayHasNoPeriod_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);

        var originalId = await PostAndSaveAsync(
            context, CreateService(context), data, JanuaryDate, 100m);

        // "Today" moves to a date no period covers.
        var service = CreateService(
            context, new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var result = await service.ReverseAsync(originalId, "Reason");

        AssertFailure(result, JournalEntryErrors.PeriodNotFoundCode);
    }

    [Fact]
    public async Task ReverseAsync_WhenTodaysPeriodIsClosed_ShouldFail()
    {
        using var context = CreateContext();
        var data = await SeedAsync(context);
        var service = CreateService(context);

        var originalId = await PostAndSaveAsync(
            context, service, data, JanuaryDate, 100m);

        data.February.Close(Now, "tester");
        await context.SaveChangesAsync();

        var result = await service.ReverseAsync(originalId, "Reason");

        AssertFailure(result, JournalEntryErrors.PeriodClosedCode);
    }

    // ---------- Helpers ----------

    private sealed record SeedData(
        Account Cash,
        Account Sales,
        AccountingPeriod January,
        AccountingPeriod February);

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new StoreXDbContext(options);
    }

    private static PostingService CreateService(
        StoreXDbContext context,
        DateTime? now = null,
        IBranchLookup? branches = null)
    {
        return new PostingService(
            context,
            new FixedClock(now ?? Now),
            branches ?? new FakeBranchLookup());
    }

    private static async Task<SeedData> SeedAsync(StoreXDbContext context)
    {
        var cash = new Account("1100", "Cash", AccountType.Asset, isPostable: true);
        var sales = new Account("4100", "Sales", AccountType.Revenue, isPostable: true);

        var january = new AccountingPeriod(
            "January 2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        var february = new AccountingPeriod(
            "February 2026", new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));

        context.Accounts.AddRange(cash, sales);
        context.AccountingPeriods.AddRange(january, february);
        await context.SaveChangesAsync();

        return new SeedData(cash, sales, january, february);
    }

    private static PostJournalLineRequest Line(
        Guid accountId,
        decimal debit,
        decimal credit,
        PartyType? partyType = null,
        Guid? partyId = null,
        string? description = null)
    {
        return new PostJournalLineRequest(
            accountId, debit, credit, partyType, partyId, description);
    }

    // Cash debit / Sales credit for the given amount.
    private static PostJournalEntryRequest Request(
        SeedData data,
        DateOnly date,
        string sourceType,
        Guid sourceId,
        decimal amount)
    {
        return new PostJournalEntryRequest(
            BranchId,
            date,
            sourceType,
            sourceId,
            "Test entry",
            [
                Line(data.Cash.Id, amount, 0m),
                Line(data.Sales.Id, 0m, amount)
            ]);
    }

    private static async Task<Guid> PostAndSaveAsync(
        StoreXDbContext context,
        PostingService service,
        SeedData data,
        DateOnly date,
        decimal amount)
    {
        var result = await service.PostAsync(
            Request(data, date, "Sales", Guid.NewGuid(), amount));

        Assert.True(result.IsSuccess, result.Error.Description);

        await context.SaveChangesAsync();

        return result.Value;
    }

    private static void AssertFailure(Result<Guid> result, string expectedCode)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(expectedCode, result.Error.Code);
    }

    private sealed class FakeBranchLookup : IBranchLookup
    {
        private readonly bool _exists;
        private readonly bool _isActive;

        public FakeBranchLookup(bool exists = true, bool isActive = true)
        {
            _exists = exists;
            _isActive = isActive;
        }

        public Task<BranchLookupResponse?> FindByIdAsync(
            Guid branchId,
            CancellationToken cancellationToken = default)
        {
            BranchLookupResponse? response = _exists
                ? new BranchLookupResponse(branchId, "MAIN", "Main branch", _isActive)
                : null;

            return Task.FromResult(response);
        }
    }

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTime utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTime UtcNow { get; }
    }
}
