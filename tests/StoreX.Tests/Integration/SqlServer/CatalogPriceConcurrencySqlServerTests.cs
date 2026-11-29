using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Modules.Catalog.Domain;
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
}
