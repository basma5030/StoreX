using System.Collections.Generic;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Persistence.Auditing;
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
            .GetRequiredService<StoreXDbContext>();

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
        Guid currentPriceId;

        await using (var seedScope = _fixture.CreateScope())
        {
            var db = seedScope.ServiceProvider
                .GetRequiredService<StoreXDbContext>();

            var category = new Category($"C{suffix}", "Concurrent approval category");
            var unit = new Unit($"U{suffix}", "Concurrent approval unit");
            var item = new Item($"I{suffix}", "Concurrent approval item", category.Id, unit.Id);
            var currentPrice = new Price(item.Id, 120m, DateTime.UtcNow.AddDays(-1));

            var firstProposal = new PriceProposal();
            firstProposal.AddLine(item.Id, 150m, currentPrice.Id);
            var secondProposal = new PriceProposal();
            secondProposal.AddLine(item.Id, 175m, currentPrice.Id);

            db.AddRange(category, unit, item, currentPrice, firstProposal, secondProposal);
            await db.SaveChangesAsync();

            itemId = item.Id;
            currentPriceId = currentPrice.Id;
            firstProposalId = firstProposal.Id;
            secondProposalId = secondProposal.Id;
        }

        var barrier = new PriceReadBarrierInterceptor();

        {
            await using var firstScope = _fixture.CreateScope();
            await using var secondScope = _fixture.CreateScope();
            await using var firstDb = CreateDbContext(firstScope, barrier);
            await using var secondDb = CreateDbContext(secondScope, barrier);

            var firstService = new PriceProposalService(
                firstDb,
                firstScope.ServiceProvider.GetRequiredService<IClock>(),
                firstScope.ServiceProvider.GetRequiredService<ICurrentUser>());
            var secondService = new PriceProposalService(
                secondDb,
                secondScope.ServiceProvider.GetRequiredService<IClock>(),
                secondScope.ServiceProvider.GetRequiredService<ICurrentUser>());

            var results = await Task.WhenAll(
                firstService.ApproveAsync(firstProposalId),
                secondService.ApproveAsync(secondProposalId));

            Assert.Equal(2, barrier.Arrivals);
            Assert.Single(results, result => result.IsSuccess);
            Assert.Single(results, result => !result.IsSuccess);

        }

        await using var verificationScope = _fixture.CreateScope();
        var verificationDb = verificationScope.ServiceProvider
            .GetRequiredService<StoreXDbContext>();

        var prices = await verificationDb.Prices
            .AsNoTracking()
            .Where(price => price.ItemId == itemId)
            .ToListAsync();

        var openPrices = prices.Where(price => price.ValidToUtc == null).ToList();
        Assert.Single(openPrices);
        Assert.Contains(openPrices[0].Amount, new[] { 150m, 175m });

        var historicalPrice = Assert.Single(prices, price => price.Id == currentPriceId);
        Assert.NotNull(historicalPrice.ValidToUtc);

        var proposals = await verificationDb.PriceProposals
            .AsNoTracking()
            .Where(proposal =>
                proposal.Id == firstProposalId || proposal.Id == secondProposalId)
            .ToListAsync();

        Assert.Single(proposals, proposal => proposal.Status == PriceProposalStatus.Approved);
        Assert.Single(proposals, proposal => proposal.Status == PriceProposalStatus.Pending);
    }

    [SqlServerFact]
    public async Task ConcurrentApprovals_ForSameProposal_ShouldCommitOnlyOnce()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid itemId;
        Guid proposalId;

        await using (var seedScope = _fixture.CreateScope())
        {
            var db = seedScope.ServiceProvider
                .GetRequiredService<StoreXDbContext>();

            var category = new Category($"C{suffix}", "Same proposal category");
            var unit = new Unit($"U{suffix}", "Same proposal unit");
            var item = new Item($"I{suffix}", "Same proposal item", category.Id, unit.Id);
            var currentPrice = new Price(item.Id, 100m, DateTime.UtcNow.AddDays(-1));

            var proposal = new PriceProposal();
            proposal.AddLine(item.Id, 140m, currentPrice.Id);

            db.AddRange(category, unit, item, currentPrice, proposal);
            await db.SaveChangesAsync();

            itemId = item.Id;
            proposalId = proposal.Id;
        }

        var barrier = new PriceReadBarrierInterceptor();

        {
            await using var firstScope = _fixture.CreateScope();
            await using var secondScope = _fixture.CreateScope();
            await using var firstDb = CreateDbContext(firstScope, barrier);
            await using var secondDb = CreateDbContext(secondScope, barrier);

            var firstService = new PriceProposalService(
                firstDb,
                firstScope.ServiceProvider.GetRequiredService<IClock>(),
                firstScope.ServiceProvider.GetRequiredService<ICurrentUser>());
            var secondService = new PriceProposalService(
                secondDb,
                secondScope.ServiceProvider.GetRequiredService<IClock>(),
                secondScope.ServiceProvider.GetRequiredService<ICurrentUser>());

            var results = await Task.WhenAll(
                firstService.ApproveAsync(proposalId),
                secondService.ApproveAsync(proposalId));

            Assert.Equal(2, barrier.Arrivals);
            Assert.Single(results, result => result.IsSuccess);
            Assert.Single(results, result => !result.IsSuccess);

        }

        await using var verificationScope = _fixture.CreateScope();
        var verificationDb = verificationScope.ServiceProvider
            .GetRequiredService<StoreXDbContext>();

        var proposalInDb = await verificationDb.PriceProposals
            .AsNoTracking()
            .SingleAsync(proposal => proposal.Id == proposalId);
        Assert.Equal(PriceProposalStatus.Approved, proposalInDb.Status);

        var openPrices = await verificationDb.Prices
            .AsNoTracking()
            .Where(price => price.ItemId == itemId && price.ValidToUtc == null)
            .ToListAsync();

        Assert.Single(openPrices);
        Assert.Equal(140m, openPrices[0].Amount);

        var allPrices = await verificationDb.Prices
            .AsNoTracking()
            .Where(price => price.ItemId == itemId)
            .ToListAsync();
        Assert.Equal(2, allPrices.Count);
    }

    private StoreXDbContext CreateDbContext(
        AsyncServiceScope scope,
        PriceReadBarrierInterceptor barrier)
    {
        var auditInterceptor = scope.ServiceProvider
            .GetRequiredService<AuditSaveChangesInterceptor>();

        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseSqlServer(_fixture.ConnectionString)
            .AddInterceptors(auditInterceptor, barrier)
            .Options;

        return new StoreXDbContext(options);
    }

    private sealed class PriceReadBarrierInterceptor : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _bothReadsCompleted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly HashSet<DbContext> _arrivedContexts =
            new(ReferenceEqualityComparer.Instance);
        private readonly object _sync = new();

        private int _arrivals;

        public int Arrivals => Volatile.Read(ref _arrivals);

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            var isOpenPriceQuery =
                command.CommandText.Contains(
                    "[catalog].[Prices]",
                    StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains(
                    "[ValidToUtc]",
                    StringComparison.OrdinalIgnoreCase);

            if (isOpenPriceQuery && eventData.Context is { } context)
            {
                bool isFirstArrivalForContext;
                lock (_sync)
                    isFirstArrivalForContext = _arrivedContexts.Add(context);

                if (isFirstArrivalForContext)
                {
                    if (Interlocked.Increment(ref _arrivals) == 2)
                        _bothReadsCompleted.TrySetResult();

                    await _bothReadsCompleted.Task.WaitAsync(
                        TimeSpan.FromSeconds(15),
                        cancellationToken);
                }
            }

            return result;
        }
    }
}
