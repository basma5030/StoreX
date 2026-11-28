using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Modules.Catalog.Application;
using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Tests;

public class PriceServiceTests
{
    [Fact]
    public async Task GetPriceAtAsync_ShouldReturnCorrectPrice_ForGivenDate()
    {
        // Arrange
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();

        var category = new Category("C1", "Cat 1");
        var unit = new Unit("U1", "Unit 1");
        var item = new Item("I1", "Item 1", category.Id, unit.Id);

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Items.Add(item);

        var price1 = new Price(item.Id, 100m, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        price1.Close(new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc)); 

        var price2 = new Price(item.Id, 150m, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc)); 

        dbContext.Prices.AddRange(price1, price2);
        await dbContext.SaveChangesAsync();

        var service = scope.ServiceProvider.GetRequiredService<IPriceService>();

        
        var result1 = await service.GetPriceAtAsync(item.Id, new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc));

       
        var result2 = await service.GetPriceAtAsync(item.Id, new DateTime(2026, 2, 15, 0, 0, 0, DateTimeKind.Utc));

        
        Assert.NotNull(result1);
        Assert.Equal(100m, result1.Amount);

        Assert.NotNull(result2);
        Assert.Equal(150m, result2.Amount);
    }

    [Fact]
    public async Task GetPricesAtAsync_ShouldReturnBatchPrices()
    {
        // Arrange
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();

        var category = new Category("C1", "Cat 1");
        var unit = new Unit("U1", "Unit 1");
        var item1 = new Item("I1", "Item 1", category.Id, unit.Id);
        var item2 = new Item("I2", "Item 2", category.Id, unit.Id);

        dbContext.Categories.Add(category);
        dbContext.Units.Add(unit);
        dbContext.Items.AddRange(item1, item2);

        var validDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        dbContext.Prices.Add(new Price(item1.Id, 100m, validDate));
        dbContext.Prices.Add(new Price(item2.Id, 200m, validDate));

        await dbContext.SaveChangesAsync();

        var service = scope.ServiceProvider.GetRequiredService<IPriceService>();

        // Act
        var result = await service.GetPricesAtAsync(new[] { item1.Id, item2.Id }, validDate);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Contains(result, r => r.ItemId == item1.Id && r.Amount == 100m);
        Assert.Contains(result, r => r.ItemId == item2.Id && r.Amount == 200m);
    }
}
