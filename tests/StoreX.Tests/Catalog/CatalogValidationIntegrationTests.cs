using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Tests.Catalog;

public sealed class CatalogValidationIntegrationTests
{
    [Fact]
    public async Task CreateCategory_WhenNameExceedsMaximumLength_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);

        var response = await client.PostAsJsonAsync(
            "/api/categories",
            new
            {
                Code = "CAT-001",
                Name = new string('C', 151)
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateUnit_WhenNameExceedsMaximumLength_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);

        var response = await client.PostAsJsonAsync(
            "/api/units",
            new
            {
                Code = "UNIT-001",
                Name = new string('U', 151)
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateItem_WhenNameExceedsMaximumLength_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var (categoryId, unitId) = await SeedCategoryAndUnitAsync(factory);

        var response = await client.PostAsJsonAsync(
            "/api/items",
            new
            {
                Code = "ITEM-001",
                Name = new string('I', 201),
                CategoryId = categoryId,
                UnitId = unitId
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreatePriceProposal_WhenAmountIsNotPositive_ShouldReturnBadRequest()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var itemId = await SeedItemAsync(factory);

        var response = await client.PostAsJsonAsync(
            "/api/price-proposals",
            new
            {
                Lines = new[]
                {
                    new
                    {
                        ItemId = itemId,
                        ProposedAmount = 0m
                    }
                }
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(1.001)]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10000000000000000.00)]
    public async Task CreatePriceProposal_WhenAmountHasInvalidPrecisionOrRange_ShouldReturnBadRequest(decimal amount)
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var itemId = await SeedItemAsync(factory);

        var response = await client.PostAsJsonAsync(
            "/api/price-proposals",
            new
            {
                Lines = new[]
                {
                    new
                    {
                        ItemId = itemId,
                        ProposedAmount = amount
                    }
                }
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetPriceProposal_WhenItDoesNotExist_ShouldReturnNotFound()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);

        var response = await client.GetAsync(
            $"/api/price-proposals/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RejectPriceProposal_WhenItWasAlreadyApproved_ShouldReturnConflict()
    {
        using var factory = new StoreXApiFactory();
        using var client = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        using var approverClient = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var itemId = await SeedItemAsync(factory);

        var createResponse = await client.PostAsJsonAsync(
            "/api/price-proposals",
            new
            {
                Lines = new[]
                {
                    new
                    {
                        ItemId = itemId,
                        ProposedAmount = 25m
                    }
                }
            });

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var proposal = await createResponse.Content.ReadFromJsonAsync<PriceProposalResponseForTest>();
        Assert.NotNull(proposal);

        var approveResponse = await approverClient.PostAsync(
            $"/api/price-proposals/{proposal.Id}/approve",
            content: null);

        Assert.Equal(HttpStatusCode.OK, approveResponse.StatusCode);

        var rejectResponse = await approverClient.PostAsync(
            $"/api/price-proposals/{proposal.Id}/reject",
            content: null);

        Assert.Equal(HttpStatusCode.Conflict, rejectResponse.StatusCode);
    }


    [Fact]
    public async Task ApprovePriceProposal_WhenCreatorAttemptsSelfApproval_ShouldReturnForbiddenAndRemainPending()
    {
        using var factory = new StoreXApiFactory();
        using var creatorClient = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        using var approverClient = await StoreXTestClient.CreateAuthenticatedClientAsync(factory);
        var itemId = await SeedItemAsync(factory);

        var createResponse = await creatorClient.PostAsJsonAsync(
            "/api/price-proposals",
            new
            {
                Lines = new[]
                {
                    new
                    {
                        ItemId = itemId,
                        ProposedAmount = 25m
                    }
                }
            });

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var proposal = await createResponse.Content.ReadFromJsonAsync<PriceProposalResponseForTest>();
        Assert.NotNull(proposal);

        var selfApprovalResponse = await creatorClient.PostAsync(
            $"/api/price-proposals/{proposal.Id}/approve",
            content: null);

        Assert.Equal(HttpStatusCode.Forbidden, selfApprovalResponse.StatusCode);

        var pendingProposal = await factory.Services.GetRequiredService<StoreXDbContext>()
            .PriceProposals
            .AsNoTracking()
            .SingleAsync(item => item.Id == proposal.Id);
        Assert.Equal(PriceProposalStatus.Pending, pendingProposal.Status);

        var prices = await factory.Services.GetRequiredService<StoreXDbContext>()
            .Prices
            .AsNoTracking()
            .Where(price => price.ItemId == itemId)
            .ToListAsync();
        Assert.Empty(prices);

        var approvalResponse = await approverClient.PostAsync(
            $"/api/price-proposals/{proposal.Id}/approve",
            content: null);

        Assert.Equal(HttpStatusCode.OK, approvalResponse.StatusCode);
    }

    private static async Task<(Guid CategoryId, Guid UnitId)> SeedCategoryAndUnitAsync(
        StoreXApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();

        var category = new Category("CAT-SEED", "Seed Category");
        var unit = new Unit("UNIT-SEED", "Seed Unit");

        dbContext.AddRange(category, unit);
        await dbContext.SaveChangesAsync();

        return (category.Id, unit.Id);
    }

    private static async Task<Guid> SeedItemAsync(StoreXApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreXDbContext>();

        var category = new Category("CAT-SEED", "Seed Category");
        var unit = new Unit("UNIT-SEED", "Seed Unit");
        var item = new Item("ITEM-SEED", "Seed Item", category.Id, unit.Id);

        dbContext.AddRange(category, unit, item);
        await dbContext.SaveChangesAsync();

        return item.Id;
    }

    private sealed record PriceProposalResponseForTest(Guid Id);
}
