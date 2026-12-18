using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Modules.Catalog.Application;
using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Modules.Catalog.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class PriceProposalServiceTests
{
    [Fact]
    public async Task ApproveAsync_ShouldUseClockUtcNow_WhenClosingAndCreatingPrices()
    {
        var expectedNow = new DateTime(2026, 11, 29, 12, 30, 0, DateTimeKind.Utc);
        using var factory = new StoreXApiFactory(clock: new FixedClock(expectedNow));
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IPriceProposalService>();

        var category = new Category("C1", "Cat 1");
        var unit = new Unit("U1", "Unit 1");
        var item = new Item("I1", "Item 1", category.Id, unit.Id);

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Items.Add(item);

        var oldPrice = new Price(item.Id, 100m, expectedNow.AddDays(-5));
        dbContext.Prices.Add(oldPrice);
        await dbContext.SaveChangesAsync();

        var request = new CreatePriceProposalRequest(new List<PriceProposalLineRequest>
        {
            new(item.Id, 150m)
        });

        var createResult = await service.CreateAsync(request);
        Assert.True(createResult.IsSuccess);
        var proposalId = createResult.Value!.Id;

        var approveResult = await service.ApproveAsync(proposalId);

        Assert.True(approveResult.IsSuccess);
        Assert.Equal("Approved", approveResult.Value!.Status);

        var pricesInDb = await dbContext.Prices
            .Where(p => p.ItemId == item.Id)
            .OrderBy(p => p.ValidFromUtc)
            .ToListAsync();

        Assert.Equal(2, pricesInDb.Count);

        var closedPrice = pricesInDb.First(p => p.Amount == 100m);
        Assert.Equal(expectedNow, closedPrice.ValidToUtc);

        var newActivePrice = pricesInDb.First(p => p.Amount == 150m);
        Assert.Equal(expectedNow, newActivePrice.ValidFromUtc);
        Assert.Null(newActivePrice.ValidToUtc);
    }


    [Fact]
    public async Task ApproveAsync_ShouldRejectProposal_WhenANewerPriceWasPublishedAfterProposalCreation()
    {
        var expectedNow = new DateTime(2026, 11, 29, 12, 30, 0, DateTimeKind.Utc);
        using var factory = new StoreXApiFactory(clock: new FixedClock(expectedNow));
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IPriceProposalService>();

        var category = new Category("C1", "Cat 1");
        var unit = new Unit("U1", "Unit 1");
        var item = new Item("I1", "Item 1", category.Id, unit.Id);
        dbContext.AddRange(category, unit, item);
        await dbContext.SaveChangesAsync();

        var createResult = await service.CreateAsync(new CreatePriceProposalRequest(
            new List<PriceProposalLineRequest> { new(item.Id, 150m) }));
        Assert.True(createResult.IsSuccess);

        dbContext.Prices.Add(new Price(item.Id, 175m, expectedNow.AddMinutes(1)));
        await dbContext.SaveChangesAsync();

        var approveResult = await service.ApproveAsync(createResult.Value!.Id);

        Assert.False(approveResult.IsSuccess);
        var proposal = await dbContext.PriceProposals
            .AsNoTracking()
            .SingleAsync(p => p.Id == createResult.Value.Id);
        Assert.Equal(PriceProposalStatus.Pending, proposal.Status);

        var prices = await dbContext.Prices
            .AsNoTracking()
            .Where(p => p.ItemId == item.Id && p.ValidToUtc == null)
            .ToListAsync();
        Assert.Single(prices);
        Assert.Equal(175m, prices[0].Amount);
    }


    [Fact]
    public async Task ApproveAsync_ShouldRejectOlderProposal_WhenANewerProposalWasApprovedAtTheSameTimestamp()
    {
        var expectedNow = new DateTime(2026, 11, 29, 12, 30, 0, DateTimeKind.Utc);
        using var factory = new StoreXApiFactory(clock: new FixedClock(expectedNow));
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IPriceProposalService>();

        var category = new Category("C1", "Cat 1");
        var unit = new Unit("U1", "Unit 1");
        var item = new Item("I1", "Item 1", category.Id, unit.Id);
        dbContext.AddRange(category, unit, item);
        dbContext.Prices.Add(new Price(item.Id, 100m, expectedNow.AddDays(-1)));
        await dbContext.SaveChangesAsync();

        var olderProposalResult = await service.CreateAsync(new CreatePriceProposalRequest(
            new List<PriceProposalLineRequest> { new(item.Id, 150m) }));
        Assert.True(olderProposalResult.IsSuccess);

        var newerProposalResult = await service.CreateAsync(new CreatePriceProposalRequest(
            new List<PriceProposalLineRequest> { new(item.Id, 175m) }));
        Assert.True(newerProposalResult.IsSuccess);

        var newerApproval = await service.ApproveAsync(newerProposalResult.Value!.Id);
        Assert.True(newerApproval.IsSuccess);

        var olderApproval = await service.ApproveAsync(olderProposalResult.Value!.Id);

        Assert.False(olderApproval.IsSuccess);
        Assert.Equal("Catalog.PriceProposal.Concurrency", olderApproval.Error!.Code);

        var olderProposal = await dbContext.PriceProposals
            .AsNoTracking()
            .SingleAsync(proposal => proposal.Id == olderProposalResult.Value.Id);
        Assert.Equal(PriceProposalStatus.Pending, olderProposal.Status);

        var currentPrice = await dbContext.Prices
            .AsNoTracking()
            .SingleAsync(price => price.ItemId == item.Id && price.ValidToUtc == null);
        Assert.Equal(175m, currentPrice.Amount);
    }

    [Fact]
    public async Task CancelAsync_ShouldCancelPendingProposalAndPersistStatus()
    {
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();

        var dbContext = scope.ServiceProvider.GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IPriceProposalService>();

        var category = new Category("C1", "Cat 1");
        var unit = new Unit("U1", "Unit 1");
        var item = new Item("I1", "Item 1", category.Id, unit.Id);

        dbContext.AddRange(category, unit, item);
        await dbContext.SaveChangesAsync();

        var createResult = await service.CreateAsync(new CreatePriceProposalRequest(
            new List<PriceProposalLineRequest> { new(item.Id, 150m) }));

        Assert.True(createResult.IsSuccess);

        var cancelResult = await service.CancelAsync(createResult.Value!.Id);

        Assert.True(cancelResult.IsSuccess);
        Assert.Equal("Cancelled", cancelResult.Value!.Status);

        var proposalInDb = await dbContext.PriceProposals
            .AsNoTracking()
            .SingleAsync(p => p.Id == createResult.Value.Id);

        Assert.Equal(PriceProposalStatus.Cancelled, proposalInDb.Status);
    }

    [Fact]
    public async Task CancelAsync_ShouldFail_WhenProposalIsAlreadyRejected()
    {
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();

        var dbContext = scope.ServiceProvider.GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IPriceProposalService>();

        var category = new Category("C1", "Cat 1");
        var unit = new Unit("U1", "Unit 1");
        var item = new Item("I1", "Item 1", category.Id, unit.Id);

        dbContext.AddRange(category, unit, item);
        await dbContext.SaveChangesAsync();

        var createResult = await service.CreateAsync(new CreatePriceProposalRequest(
            new List<PriceProposalLineRequest> { new(item.Id, 150m) }));

        Assert.True(createResult.IsSuccess);

        var rejectResult = await service.RejectAsync(createResult.Value!.Id);
        Assert.True(rejectResult.IsSuccess);

        var cancelResult = await service.CancelAsync(createResult.Value.Id);

        Assert.False(cancelResult.IsSuccess);
        Assert.Equal("Catalog.PriceProposal.InvalidState", cancelResult.Error!.Code);

        var proposalInDb = await dbContext.PriceProposals
            .AsNoTracking()
            .SingleAsync(p => p.Id == createResult.Value.Id);

        Assert.Equal(PriceProposalStatus.Rejected, proposalInDb.Status);
    }


    [Fact]
    public async Task ApproveAsync_WhenCurrentPriceStartsAtApprovalTime_ShouldReturnConflictInsteadOfThrowing()
    {
        var expectedNow = new DateTime(2026, 11, 29, 12, 30, 0, DateTimeKind.Utc);
        using var factory = new StoreXApiFactory(clock: new FixedClock(expectedNow));
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IPriceProposalService>();

        var category = new Category("C1", "Cat 1");
        var unit = new Unit("U1", "Unit 1");
        var item = new Item("I1", "Item 1", category.Id, unit.Id);
        var currentPrice = new Price(item.Id, 100m, expectedNow);
        dbContext.AddRange(category, unit, item, currentPrice);
        await dbContext.SaveChangesAsync();

        var createResult = await service.CreateAsync(new CreatePriceProposalRequest(
            new List<PriceProposalLineRequest> { new(item.Id, 150m) }));
        Assert.True(createResult.IsSuccess);

        var approveResult = await service.ApproveAsync(createResult.Value!.Id);

        Assert.True(approveResult.IsFailure);
        Assert.Equal(PriceProposalErrors.PriceStartDateConflictCode, approveResult.Error!.Code);

        var pricesInDb = await dbContext.Prices.AsNoTracking()
            .Where(price => price.ItemId == item.Id).ToListAsync();
        var onlyPrice = Assert.Single(pricesInDb);
        Assert.Null(onlyPrice.ValidToUtc);

        var proposalInDb = await dbContext.PriceProposals.AsNoTracking()
            .SingleAsync(proposal => proposal.Id == createResult.Value.Id);
        Assert.Equal(PriceProposalStatus.Pending, proposalInDb.Status);
    }

    private sealed class FixedClock(DateTime utcNow) : IClock
    {
        public DateTime UtcNow { get; } = utcNow;
    }
}
