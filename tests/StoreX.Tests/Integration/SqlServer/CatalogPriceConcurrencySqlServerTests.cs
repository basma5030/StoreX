using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Modules.Catalog.Application;
using StoreX.Api.Modules.Catalog.Domain;
using StoreX.Api.Shared;
using StoreX.Tests.Infrastructure.SqlServer;
using Xunit;

namespace StoreX.Tests.Integration.SqlServer;

[Collection(SqlServerTestCollection.Name)]
public sealed class CatalogPriceConcurrencySqlServerTests
{
    private readonly SqlServerTestFixture _fixture;

    public CatalogPriceConcurrencySqlServerTests(SqlServerTestFixture fixture)
    {
        _fixture = fixture;
    }

    [SqlServerFact]
    public async Task Database_ShouldAllowPriceHistory_ButRejectMoreThanOneOpenPricePerItem()
    {
        await using var scope = _fixture.CreateScope();
        var dbContext = scope.ServiceProvider
            .GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();

        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var category = new Category($"C{suffix}", "Concurrency category");
        var unit = new Unit($"U{suffix}", "Concurrency unit");
        var item = new Item($"I{suffix}", "Concurrency item", category.Id, unit.Id);
        dbContext.AddRange(category, unit, item);

        var firstHistoricalPrice = new Price(item.Id, 100m, DateTime.UtcNow.AddDays(-3));
        firstHistoricalPrice.Close(DateTime.UtcNow.AddDays(-2));
        var secondHistoricalPrice = new Price(item.Id, 110m, DateTime.UtcNow.AddDays(-2));
        secondHistoricalPrice.Close(DateTime.UtcNow.AddDays(-1));
        var currentPrice = new Price(item.Id, 120m, DateTime.UtcNow.AddDays(-1));
        dbContext.Prices.AddRange(firstHistoricalPrice, secondHistoricalPrice, currentPrice);
        await dbContext.SaveChangesAsync();

        dbContext.Prices.Add(new Price(item.Id, 130m, DateTime.UtcNow));
        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());

        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task ConcurrentApprovals_ForDifferentProposalsOfSameItem_ShouldPublishOnlyOneOpenPrice()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid itemId;
        Guid firstProposalId;
        Guid secondProposalId;

        await using (var seedScope = _fixture.CreateScope())
        {
            var db = seedScope.ServiceProvider
                .GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();

            var category = new Category($"C{suffix}", "Concurrent approval category");
            var unit = new Unit($"U{suffix}", "Concurrent approval unit");
            var item = new Item($"I{suffix}", "Concurrent approval item", category.Id, unit.Id);
            var firstProposal = new PriceProposal();
            firstProposal.AddLine(item.Id, 150m);
            var secondProposal = new PriceProposal();
            secondProposal.AddLine(item.Id, 175m);

            db.AddRange(category, unit, item, firstProposal, secondProposal);
            await db.SaveChangesAsync();

            itemId = item.Id;
            firstProposalId = firstProposal.Id;
            secondProposalId = secondProposal.Id;
        }

        await using var firstScope = _fixture.CreateScope();
        await using var secondScope = _fixture.CreateScope();

        var firstDb = firstScope.ServiceProvider
            .GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();
        var secondDb = secondScope.ServiceProvider
            .GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();
        var firstClock = firstScope.ServiceProvider.GetRequiredService<IClock>();
        var secondClock = secondScope.ServiceProvider.GetRequiredService<IClock>();

        var firstService = new PriceProposalService(firstDb, firstClock);
        var secondService = new PriceProposalService(secondDb, secondClock);

        var results = await Task.WhenAll(
            firstService.ApproveAsync(firstProposalId),
            secondService.ApproveAsync(secondProposalId));

        Assert.Single(results, result => result.IsSuccess);
        Assert.Single(results, result => !result.IsSuccess);

        await using var verificationScope = _fixture.CreateScope();
        var verificationDb = verificationScope.ServiceProvider
            .GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();

        var openPrices = await verificationDb.Prices
            .AsNoTracking()
            .Where(price => price.ItemId == itemId && price.ValidToUtc == null)
            .ToListAsync();

        Assert.Single(openPrices);

        var proposals = await verificationDb.PriceProposals
            .AsNoTracking()
            .Where(proposal =>
                proposal.Id == firstProposalId || proposal.Id == secondProposalId)
            .ToListAsync();

        Assert.Single(proposals, proposal => proposal.Status == PriceProposalStatus.Approved);
        Assert.Single(proposals, proposal => proposal.Status == PriceProposalStatus.Pending);
    }
}
