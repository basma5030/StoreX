using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Tests;

public class PriceTests
{
    [Fact]
    public void Constructor_ShouldSetValidValues()
    {
        var itemId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var price = new Price(itemId, 150.50m, now);

        Assert.Equal(itemId, price.ItemId);
        Assert.Equal(150.50m, price.Amount);
        Assert.Equal(now, price.ValidFromUtc);
        Assert.Null(price.ValidToUtc);
    }

    [Fact]
    public void Constructor_ShouldRejectEmptyItemId()
    {
        Assert.Throws<ArgumentException>(
            () => new Price(Guid.Empty, 100m, DateTime.UtcNow));
    }

    [Fact]
    public void Constructor_ShouldRejectZeroOrNegativeAmount()
    {
        var itemId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        Assert.Throws<ArgumentOutOfRangeException>(() => new Price(itemId, 0m, now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Price(itemId, -10m, now));
    }

    [Theory]
    [InlineData(0.001)]
    [InlineData(1.999)]
    [InlineData(-0.01)]
    public void Constructor_ShouldRejectAmountsWithInvalidPrecisionOrSign(decimal amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Price(Guid.NewGuid(), amount, DateTime.UtcNow));
    }

    [Fact]
    public void Constructor_ShouldRejectAmountAboveSqlDecimal18Scale2Maximum()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Price(Guid.NewGuid(), 10000000000000000.00m, DateTime.UtcNow));
    }

    [Fact]
    public void Constructor_ShouldAcceptMaximumSqlDecimal18Scale2Amount()
    {
        var price = new Price(Guid.NewGuid(), 9999999999999999.99m, DateTime.UtcNow);

        Assert.Equal(9999999999999999.99m, price.Amount);
    }

    [Fact]
    public void Close_ShouldSetValidToUtc()
    {
        var start = DateTime.UtcNow;
        var price = new Price(Guid.NewGuid(), 150m, start);
        var closeTime = start.AddDays(1);

        price.Close(closeTime);

        Assert.Equal(closeTime, price.ValidToUtc);
    }

    [Fact]
    public void Close_ShouldRejectDateBeforeOrEqualToValidFromUtc()
    {
        var start = DateTime.UtcNow;
        var price = new Price(Guid.NewGuid(), 150m, start);

        Assert.Throws<ArgumentException>(() => price.Close(start));
        Assert.Throws<ArgumentException>(() => price.Close(start.AddHours(-1)));
        Assert.Null(price.ValidToUtc);
    }

    [Fact]
    public void Close_ShouldRejectClosingAnAlreadyClosedPrice()
    {
        var start = DateTime.UtcNow;
        var price = new Price(Guid.NewGuid(), 150m, start);
        price.Close(start.AddDays(1));

        Assert.Throws<InvalidOperationException>(
            () => price.Close(start.AddDays(2)));
        Assert.Equal(start.AddDays(1), price.ValidToUtc);
    }
}
