using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Tests;

public class PriceTests
{
    [Fact]
    public void Constructor_ShouldSetValidValues()
    {
        // Arrange
        var itemId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        // Act
        var price = new Price(itemId, 150.50m, now);

        // Assert
        Assert.Equal(itemId, price.ItemId);
        Assert.Equal(150.50m, price.Amount);
        Assert.Equal(now, price.ValidFromUtc);
        Assert.Null(price.ValidToUtc); 
    }

    [Fact]
    public void Constructor_ShouldRejectZeroOrNegativeAmount()
    {
        var itemId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        Assert.Throws<ArgumentException>(() => new Price(itemId, 0, now));
        Assert.Throws<ArgumentException>(() => new Price(itemId, -10, now));
    }

    [Fact]
    public void Close_ShouldSetValidToUtc()
    {
        // Arrange
        var price = new Price(Guid.NewGuid(), 150m, DateTime.UtcNow);
        var closeTime = DateTime.UtcNow.AddDays(1);

        // Act
        price.Close(closeTime);

        // Assert
        Assert.Equal(closeTime, price.ValidToUtc);
    }

    [Fact]
    public void Close_ShouldRejectDateBeforeValidFromUtc()
    {
        // Arrange
        var start = DateTime.UtcNow;
        var price = new Price(Guid.NewGuid(), 150m, start);

        
        Assert.Throws<ArgumentException>(() => price.Close(start.AddHours(-1)));
    }
}
