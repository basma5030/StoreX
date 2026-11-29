using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Tests.Catalog;

public sealed class CatalogEfConfigurationTests
{
    [Fact]
    public void CatalogEntities_ShouldMapToCatalogSchemaAndExpectedTables()
    {
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<StoreXDbContext>().Model;

        AssertTable<Category>(model, "Categories");
        AssertTable<Unit>(model, "Units");
        AssertTable<Item>(model, "Items");
        AssertTable<Price>(model, "Prices");
        AssertTable<PriceProposal>(model, "PriceProposals");
        AssertTable<PriceProposalLine>(model, "PriceProposalLines");
    }

    [Fact]
    public void CatalogCodeAndNameProperties_ShouldHaveExpectedConstraints()
    {
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<StoreXDbContext>().Model;

        AssertProperty<Category>(model, nameof(Category.Code), 20, required: true);
        AssertProperty<Category>(model, nameof(Category.Name), 150, required: true);
        AssertProperty<Unit>(model, nameof(Unit.Code), 20, required: true);
        AssertProperty<Unit>(model, nameof(Unit.Name), 150, required: true);
        AssertProperty<Item>(model, nameof(Item.Code), 50, required: true);
        AssertProperty<Item>(model, nameof(Item.Name), 200, required: true);

        AssertUniqueIndex<Category>(model, nameof(Category.Code));
        AssertUniqueIndex<Unit>(model, nameof(Unit.Code));
        AssertUniqueIndex<Item>(model, nameof(Item.Code));
    }

    [Fact]
    public void PriceConfiguration_ShouldEnforceDecimalPrecisionOpenPriceUniquenessAndRestrictDelete()
    {
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<StoreXDbContext>().Model;
        var price = model.FindEntityType(typeof(Price))!;

        Assert.Equal("decimal(18,2)", price.FindProperty(nameof(Price.Amount))!.GetColumnType());
        Assert.Equal("datetime2", price.FindProperty(nameof(Price.ValidFromUtc))!.GetColumnType());
        Assert.Equal("datetime2", price.FindProperty(nameof(Price.ValidToUtc))!.GetColumnType());

        var openPriceIndex = Assert.Single(
            price.GetIndexes(),
            index => index.IsUnique &&
                index.Properties.Select(property => property.Name)
                    .SequenceEqual(new[] { nameof(Price.ItemId) }));

        Assert.Equal("[ValidToUtc] IS NULL", openPriceIndex.GetFilter());
        Assert.Equal("UX_Prices_ItemId_Open", openPriceIndex.GetDatabaseName());
        AssertDeleteBehavior<Price>(model, nameof(Price.ItemId), DeleteBehavior.Restrict);
    }

    [Fact]
    public void ProposalConfiguration_ShouldEnforceRowVersionLineConstraintsAndDeleteRules()
    {
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<StoreXDbContext>().Model;

        var proposal = model.FindEntityType(typeof(PriceProposal))!;
        var rowVersion = proposal.FindProperty(nameof(PriceProposal.RowVersion))!;
        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);

        var line = model.FindEntityType(typeof(PriceProposalLine))!;
        Assert.Equal("decimal(18,2)",
            line.FindProperty(nameof(PriceProposalLine.ProposedAmount))!.GetColumnType());
        AssertUniqueIndex<PriceProposalLine>(
            model,
            nameof(PriceProposalLine.PriceProposalId),
            nameof(PriceProposalLine.ItemId));

        AssertDeleteBehavior<PriceProposalLine>(
            model,
            nameof(PriceProposalLine.PriceProposalId),
            DeleteBehavior.Cascade);
        AssertDeleteBehavior<PriceProposalLine>(
            model,
            nameof(PriceProposalLine.ItemId),
            DeleteBehavior.Restrict);
    }

    [Fact]
    public void CatalogSoftDeletableEntities_ShouldHaveGlobalSoftDeleteFilters()
    {
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetRequiredService<StoreXDbContext>().Model;

        Assert.NotEmpty(model.FindEntityType(typeof(Category))!.GetDeclaredQueryFilters());
        Assert.NotEmpty(model.FindEntityType(typeof(Unit))!.GetDeclaredQueryFilters());
        Assert.NotEmpty(model.FindEntityType(typeof(Item))!.GetDeclaredQueryFilters());
    }

    private static void AssertTable<TEntity>(IModel model, string tableName)
    {
        var entity = model.FindEntityType(typeof(TEntity))!;
        Assert.Equal(tableName, entity.GetTableName());
        Assert.Equal("catalog", entity.GetSchema());
        Assert.NotNull(entity.FindPrimaryKey());
    }

    private static void AssertProperty<TEntity>(
        IModel model,
        string propertyName,
        int maxLength,
        bool required)
    {
        var property = model.FindEntityType(typeof(TEntity))!.FindProperty(propertyName)!;
        Assert.Equal(maxLength, property.GetMaxLength());
        Assert.Equal(!required, property.IsNullable);
    }

    private static void AssertUniqueIndex<TEntity>(IModel model, params string[] propertyNames)
    {
        var entity = model.FindEntityType(typeof(TEntity))!;
        Assert.Contains(
            entity.GetIndexes(),
            index => index.IsUnique &&
                index.Properties.Select(property => property.Name).SequenceEqual(propertyNames));
    }

    private static void AssertDeleteBehavior<TEntity>(
        IModel model,
        string foreignKeyProperty,
        DeleteBehavior expected)
    {
        var entity = model.FindEntityType(typeof(TEntity))!;
        var foreignKey = Assert.Single(
            entity.GetForeignKeys(),
            key => key.Properties.Any(property => property.Name == foreignKeyProperty));
        Assert.Equal(expected, foreignKey.DeleteBehavior);
    }
}
