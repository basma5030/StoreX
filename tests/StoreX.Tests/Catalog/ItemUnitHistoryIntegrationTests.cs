using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Tests.Catalog;

public sealed class ItemUnitHistoryIntegrationTests
{
    [Fact]
    public async Task UpdateItem_WhenPriceHistoryExistsAndUnitChanges_ShouldReturnConflictAndPreserveOriginalUnit()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var seeded = await SeedItemWithPriceAsync(factory);

        var response = await client.PutAsJsonAsync(
            $"/api/items/{seeded.ItemId}",
            new
            {
                Name = "Updated item",
                CategoryId = seeded.CategoryId,
                UnitId = seeded.NewUnitId
            });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();
        var item = await dbContext.Items.SingleAsync(x => x.Id == seeded.ItemId);

        Assert.Equal(seeded.OriginalUnitId, item.UnitId);
        Assert.True(await dbContext.Prices.AnyAsync(x => x.ItemId == seeded.ItemId));
    }

    [Fact]
    public async Task UpdateItem_WhenProposalHistoryExistsAndUnitChanges_ShouldReturnConflictAndPreserveOriginalUnit()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var seeded = await SeedItemWithProposalAsync(factory);

        var response = await client.PutAsJsonAsync(
            $"/api/items/{seeded.ItemId}",
            new
            {
                Name = "Updated item",
                CategoryId = seeded.CategoryId,
                UnitId = seeded.NewUnitId
            });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();
        var item = await dbContext.Items.SingleAsync(x => x.Id == seeded.ItemId);

        Assert.Equal(seeded.OriginalUnitId, item.UnitId);
        Assert.True(await dbContext.PriceProposalLines.AnyAsync(x => x.ItemId == seeded.ItemId));
    }

    private static async Task<SeededItem> SeedItemWithPriceAsync(StoreXApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();

        var category = new Category($"CAT-{Guid.NewGuid():N}"[..12], "Price history category");
        var originalUnit = new Unit($"UNIT-{Guid.NewGuid():N}"[..12], "Original unit");
        var newUnit = new Unit($"UNIT-{Guid.NewGuid():N}"[..12], "Replacement unit");
        var item = new Item($"ITEM-{Guid.NewGuid():N}"[..13], "Item with price", category.Id, originalUnit.Id);
        var price = new Price(item.Id, 25m, DateTime.UtcNow);

        dbContext.AddRange(category, originalUnit, newUnit, item, price);
        await dbContext.SaveChangesAsync();

        return new SeededItem(item.Id, category.Id, originalUnit.Id, newUnit.Id);
    }

    private static async Task<SeededItem> SeedItemWithProposalAsync(StoreXApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();

        var category = new Category($"CAT-{Guid.NewGuid():N}"[..12], "Proposal history category");
        var originalUnit = new Unit($"UNIT-{Guid.NewGuid():N}"[..12], "Original unit");
        var newUnit = new Unit($"UNIT-{Guid.NewGuid():N}"[..12], "Replacement unit");
        var item = new Item($"ITEM-{Guid.NewGuid():N}"[..13], "Item with proposal", category.Id, originalUnit.Id);
        var proposal = new PriceProposal();
        proposal.AddLine(item.Id, 30m);

        dbContext.AddRange(category, originalUnit, newUnit, item, proposal);
        await dbContext.SaveChangesAsync();

        return new SeededItem(item.Id, category.Id, originalUnit.Id, newUnit.Id);
    }

    private sealed record SeededItem(
        Guid ItemId,
        Guid CategoryId,
        Guid OriginalUnitId,
        Guid NewUnitId);
}
