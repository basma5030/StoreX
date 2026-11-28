using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Modules.Catalog.Application;
using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Tests;

public class PriceProposalServiceTests
{
    [Fact]
    public async Task ApproveAsync_ShouldCloseOldPrice_AndCreateNewPrice()
    {
        // Arrange
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IPriceProposalService>();

        var category = new Category("C1", "Cat 1");
        var unit = new Unit("U1", "Unit 1");
        var item = new Item("I1", "Item 1", category.Id, unit.Id);

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Items.Add(item);

        var oldPriceDate = DateTime.UtcNow.AddDays(-5);
        var oldPrice = new Price(item.Id, 100m, oldPriceDate);
        dbContext.Prices.Add(oldPrice);
        await dbContext.SaveChangesAsync();

        var request = new CreatePriceProposalRequest(new List<PriceProposalLineRequest>
        {
            new(item.Id, 150m)
        });

        var createResult = await service.CreateAsync(request);
        Assert.True(createResult.IsSuccess);
        var proposalId = createResult.Value!.Id;

        // Act
        var approveResult = await service.ApproveAsync(proposalId);

        // Assert
        Assert.True(approveResult.IsSuccess);
        Assert.Equal("Approved", approveResult.Value!.Status);


        var pricesInDb = await dbContext.Prices
            .Where(p => p.ItemId == item.Id)
            .OrderBy(p => p.ValidFromUtc)
            .ToListAsync();

     
        Assert.Equal(2, pricesInDb.Count);

        var closedPrice = pricesInDb.First(p => p.Amount == 100m);
        Assert.NotNull(closedPrice.ValidToUtc);

        var newActivePrice = pricesInDb.First(p => p.Amount == 150m);
        Assert.Null(newActivePrice.ValidToUtc);
    }
}
