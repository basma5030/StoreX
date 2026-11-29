using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Tests.Catalog;

public sealed class CatalogDeletionIntegrationTests
{
    [Fact]
    public async Task DeleteCategory_WhenItemsReferenceIt_ShouldReturnConflictAndPreserveHistory()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var (categoryId, _) = await SeedItemAsync(factory);

        var response = await client.DeleteAsync($"/api/categories/{categoryId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();
        Assert.True(await dbContext.Categories.AnyAsync(category => category.Id == categoryId));
        Assert.True(await dbContext.Items.IgnoreQueryFilters()
            .AnyAsync(item => item.CategoryId == categoryId && !item.IsDeleted));
    }

    [Fact]
    public async Task DeleteUnit_WhenItemsReferenceIt_ShouldReturnConflictAndPreserveHistory()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var (_, unitId) = await SeedItemAsync(factory);

        var response = await client.DeleteAsync($"/api/units/{unitId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();
        Assert.True(await dbContext.Units.AnyAsync(unit => unit.Id == unitId));
        Assert.True(await dbContext.Items.IgnoreQueryFilters()
            .AnyAsync(item => item.UnitId == unitId && !item.IsDeleted));
    }

    [Fact]
    public async Task DeleteItem_WhenPriceHistoryExists_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var itemId = await SeedItemWithPriceAsync(factory);

        var response = await client.DeleteAsync($"/api/items/{itemId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();
        Assert.True(await dbContext.Items.AnyAsync(item => item.Id == itemId));
        Assert.True(await dbContext.Prices.AnyAsync(price => price.ItemId == itemId));
    }

    [Fact]
    public async Task DeleteItem_WhenProposalHistoryExists_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var itemId = await SeedItemWithProposalAsync(factory);

        var response = await client.DeleteAsync($"/api/items/{itemId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();
        Assert.True(await dbContext.Items.AnyAsync(item => item.Id == itemId));
        Assert.True(await dbContext.PriceProposalLines.AnyAsync(line => line.ItemId == itemId));
    }

    [Fact]
    public async Task DeleteUnusedCategory_ShouldSoftDeleteAndKeepTheDatabaseRow()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var categoryId = await SeedCategoryAsync(factory);

        var response = await client.DeleteAsync($"/api/categories/{categoryId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();

        Assert.False(await dbContext.Categories.AnyAsync(category => category.Id == categoryId));

        var archivedCategory = await dbContext.Categories
            .IgnoreQueryFilters()
            .SingleAsync(category => category.Id == categoryId);

        Assert.True(archivedCategory.IsDeleted);
        Assert.NotNull(archivedCategory.DeletedAtUtc);
    }

    private static async Task<(Guid CategoryId, Guid UnitId)> SeedItemAsync(
        StoreXApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();

        var category = new Category($"CAT-{Guid.NewGuid():N}"[..12], "History Category");
        var unit = new Unit($"UNIT-{Guid.NewGuid():N}"[..12], "History Unit");
        var item = new Item($"ITEM-{Guid.NewGuid():N}"[..13], "History Item", category.Id, unit.Id);

        dbContext.AddRange(category, unit, item);
        await dbContext.SaveChangesAsync();

        return (category.Id, unit.Id);
    }

    private static async Task<Guid> SeedCategoryAsync(StoreXApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();
        var category = new Category($"CAT-{Guid.NewGuid():N}"[..12], "Unused Category");
        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync();
        return category.Id;
    }

    private static async Task<Guid> SeedItemWithPriceAsync(StoreXApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();

        var category = new Category($"CAT-{Guid.NewGuid():N}"[..12], "Price Category");
        var unit = new Unit($"UNIT-{Guid.NewGuid():N}"[..12], "Price Unit");
        var item = new Item($"ITEM-{Guid.NewGuid():N}"[..13], "Priced Item", category.Id, unit.Id);
        var price = new Price(item.Id, 25m, DateTime.UtcNow);

        dbContext.AddRange(category, unit, item, price);
        await dbContext.SaveChangesAsync();
        return item.Id;
    }

    private static async Task<Guid> SeedItemWithProposalAsync(StoreXApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();

        var category = new Category($"CAT-{Guid.NewGuid():N}"[..12], "Proposal Category");
        var unit = new Unit($"UNIT-{Guid.NewGuid():N}"[..12], "Proposal Unit");
        var item = new Item($"ITEM-{Guid.NewGuid():N}"[..13], "Proposed Item", category.Id, unit.Id);
        var proposal = new PriceProposal();
        proposal.AddLine(item.Id, 30m);

        dbContext.AddRange(category, unit, item, proposal);
        await dbContext.SaveChangesAsync();
        return item.Id;
    }
}
