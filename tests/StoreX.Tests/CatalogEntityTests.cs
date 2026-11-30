using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Tests;

public class CatalogEntityTests
{
    [Theory]
    [InlineData("", "Category name")]
    [InlineData("   ", "Category name")]
    public void Category_ShouldRejectEmptyCode(string code, string name)
    {
        Assert.Throws<ArgumentException>(() => new Category(code, name));
    }

    [Fact]
    public void Category_ShouldNormalizeCodeAndTrimName()
    {
        var category = new Category(" cat-1 ", "  Dairy  ");

        Assert.Equal("CAT-1", category.Code);
        Assert.Equal("Dairy", category.Name);
    }

    [Fact]
    public void Category_UpdateDetails_ShouldNotChangeNameWhenNewNameIsTooLong()
    {
        var category = new Category("CAT-1", "Dairy");
        var invalidName = new string('A', 151);

        Assert.Throws<ArgumentException>(() => category.UpdateDetails(invalidName));

        Assert.Equal("Dairy", category.Name);
    }

    [Fact]
    public void Unit_ShouldNormalizeCodeAndTrimName()
    {
        var unit = new Unit(" kg ", "  Kilogram  ");

        Assert.Equal("KG", unit.Code);
        Assert.Equal("Kilogram", unit.Name);
    }

    [Fact]
    public void Unit_UpdateDetails_ShouldNotChangeNameWhenNewNameIsTooLong()
    {
        var unit = new Unit("KG", "Kilogram");
        var invalidName = new string('A', 151);

        Assert.Throws<ArgumentException>(() => unit.UpdateDetails(invalidName));

        Assert.Equal("Kilogram", unit.Name);
    }

    [Fact]
    public void Item_ShouldRejectEmptyCategoryOrUnitIds()
    {
        Assert.Throws<ArgumentException>(
            () => new Item("ITEM-1", "Milk", Guid.Empty, Guid.NewGuid()));

        Assert.Throws<ArgumentException>(
            () => new Item("ITEM-1", "Milk", Guid.NewGuid(), Guid.Empty));
    }

    [Fact]
    public void Item_UpdateDetails_ShouldNotChangeValuesWhenNameIsTooLong()
    {
        var categoryId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var item = new Item("ITEM-1", "Milk", categoryId, unitId);
        var newCategoryId = Guid.NewGuid();
        var newUnitId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(
            () => item.UpdateDetails(new string('A', 201), newCategoryId, newUnitId));

        Assert.Equal("Milk", item.Name);
        Assert.Equal(categoryId, item.CategoryId);
        Assert.Equal(unitId, item.UnitId);
    }
}
