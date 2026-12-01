using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;

namespace StoreX.Tests;

public class JournalLineTests
{
    private static readonly Guid AccountId = Guid.NewGuid();

    [Fact]
    public void Constructor_WithDebitOnly_ShouldCreateDebitLine()
    {
        var line = new JournalLine(AccountId, 100.50m, 0m);

        Assert.Equal(AccountId, line.AccountId);
        Assert.Equal(100.50m, line.Debit);
        Assert.Equal(0m, line.Credit);
        Assert.Null(line.PartyType);
        Assert.Null(line.PartyId);
        Assert.Null(line.Description);
    }

    [Fact]
    public void Constructor_WithCreditOnly_ShouldCreateCreditLine()
    {
        var line = new JournalLine(AccountId, 0m, 75m);

        Assert.Equal(0m, line.Debit);
        Assert.Equal(75m, line.Credit);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    public void Constructor_WithNegativeAmount_ShouldThrow(
        double debit,
        double credit)
    {
        Assert.Throws<ArgumentException>(() =>
            new JournalLine(AccountId, (decimal)debit, (decimal)credit));
    }

    [Fact]
    public void Constructor_WithBothDebitAndCredit_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            new JournalLine(AccountId, 10m, 10m));
    }

    [Fact]
    public void Constructor_WithZeroDebitAndCredit_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            new JournalLine(AccountId, 0m, 0m));
    }

    [Theory]
    [InlineData("10.001", "0")]
    [InlineData("0", "10.005")]
    public void Constructor_WithMoreThanTwoDecimals_ShouldThrow(
        string debit,
        string credit)
    {
        Assert.Throws<ArgumentException>(() =>
            new JournalLine(
                AccountId,
                decimal.Parse(debit, System.Globalization.CultureInfo.InvariantCulture),
                decimal.Parse(credit, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Constructor_WithTwoDecimals_ShouldSucceed()
    {
        var line = new JournalLine(AccountId, 10.25m, 0m);

        Assert.Equal(10.25m, line.Debit);
    }

    [Fact]
    public void Constructor_WithEmptyAccountId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            new JournalLine(Guid.Empty, 10m, 0m));
    }

    [Fact]
    public void Constructor_WithPartyTypeButNoPartyId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            new JournalLine(
                AccountId, 10m, 0m,
                partyType: PartyType.Customer,
                partyId: null));
    }

    [Fact]
    public void Constructor_WithPartyIdButNoPartyType_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            new JournalLine(
                AccountId, 10m, 0m,
                partyType: null,
                partyId: Guid.NewGuid()));
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public void Constructor_WithPartyTypeAndPartyId_ShouldKeepBoth(
        PartyType partyType)
    {
        var partyId = Guid.NewGuid();

        var line = new JournalLine(
            AccountId, 10m, 0m,
            partyType: partyType,
            partyId: partyId);

        Assert.Equal(partyType, line.PartyType);
        Assert.Equal(partyId, line.PartyId);
    }

    [Fact]
    public void Constructor_WithEmptyPartyId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            new JournalLine(
                AccountId, 10m, 0m,
                partyType: PartyType.Customer,
                partyId: Guid.Empty));
    }

    [Fact]
    public void Constructor_WithUndefinedPartyType_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            new JournalLine(
                AccountId, 10m, 0m,
                partyType: (PartyType)99,
                partyId: Guid.NewGuid()));
    }

    [Fact]
    public void Constructor_ShouldTrimDescription()
    {
        var line = new JournalLine(
            AccountId, 10m, 0m, description: "  Sale invoice  ");

        Assert.Equal("Sale invoice", line.Description);
    }

    [Fact]
    public void Constructor_WithBlankDescription_ShouldStoreNull()
    {
        var line = new JournalLine(
            AccountId, 10m, 0m, description: "   ");

        Assert.Null(line.Description);
    }

    [Fact]
    public void Constructor_WithTooLongDescription_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() =>
            new JournalLine(
                AccountId, 10m, 0m,
                description: new string('x', JournalLine.DescriptionMaxLength + 1)));
    }
}
