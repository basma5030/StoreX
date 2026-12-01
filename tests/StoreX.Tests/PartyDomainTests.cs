using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Parties.Domain;

namespace StoreX.Tests;

public class PartyDomainTests
{
    // ---------- Creation ----------

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public void Create_ShouldNormalizeValuesAndStartActive(PartyType type)
    {
        var party = Create(
            type,
            code: "  c-001 ",
            name: "  Ahmed Store ",
            phone: " 0100000000 ",
            email: " ahmed@example.com ",
            address: "  ",
            taxNumber: null,
            creditLimit: 1500.50m,
            notes: " VIP ");

        Assert.Equal(type, party.PartyType);
        Assert.NotEqual(Guid.Empty, party.Id);
        Assert.Equal("C-001", party.Code);
        Assert.Equal("Ahmed Store", party.Name);
        Assert.Equal("0100000000", party.Phone);
        Assert.Equal("ahmed@example.com", party.Email);
        Assert.Null(party.Address);
        Assert.Null(party.TaxNumber);
        Assert.Equal(1500.50m, party.CreditLimit);
        Assert.Equal("VIP", party.Notes);
        Assert.True(party.IsActive);
        Assert.False(party.IsArchived);
    }

    [Theory]
    [InlineData(PartyType.Customer, "")]
    [InlineData(PartyType.Customer, "   ")]
    [InlineData(PartyType.Supplier, "")]
    [InlineData(PartyType.Supplier, "   ")]
    public void Create_WithBlankCode_ShouldThrow(PartyType type, string code)
    {
        Assert.Throws<ArgumentException>(() => Create(type, code: code));
    }

    [Theory]
    [InlineData(PartyType.Customer, "")]
    [InlineData(PartyType.Customer, "   ")]
    [InlineData(PartyType.Supplier, "")]
    [InlineData(PartyType.Supplier, "   ")]
    public void Create_WithBlankName_ShouldThrow(PartyType type, string name)
    {
        Assert.Throws<ArgumentException>(() => Create(type, name: name));
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public void Create_WithTooLongCode_ShouldThrow(PartyType type)
    {
        var code = new string('A', Party.CodeMaxLength + 1);

        Assert.Throws<ArgumentException>(() => Create(type, code: code));
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public void Create_WithTooLongName_ShouldThrow(PartyType type)
    {
        var name = new string('A', Party.NameMaxLength + 1);

        Assert.Throws<ArgumentException>(() => Create(type, name: name));
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public void Create_WithNegativeCreditLimit_ShouldThrow(PartyType type)
    {
        Assert.Throws<ArgumentException>(
            () => Create(type, creditLimit: -1m));
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public void Create_WithMoreThanTwoDecimals_ShouldThrow(PartyType type)
    {
        Assert.Throws<ArgumentException>(
            () => Create(type, creditLimit: 10.005m));
    }

    [Theory]
    [InlineData("no-at-sign")]
    [InlineData("a@")]
    [InlineData("@b.com")]
    [InlineData("a b@c.com")]
    [InlineData("a@@b.com")]
    public void Create_WithInvalidEmail_ShouldThrow(string email)
    {
        Assert.Throws<ArgumentException>(
            () => Create(PartyType.Customer, email: email));
    }

    [Fact]
    public void Create_WithValidEmail_ShouldBeAccepted()
    {
        var party = Create(PartyType.Supplier, email: "sales@supplier.co");

        Assert.Equal("sales@supplier.co", party.Email);
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public void Create_WithZeroCreditLimit_ShouldBeAccepted(PartyType type)
    {
        var party = Create(type, creditLimit: 0m);

        Assert.Equal(0m, party.CreditLimit);
    }

    // ---------- UpdateDetails ----------

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public void UpdateDetails_ShouldChangeFieldsAndKeepCode(PartyType type)
    {
        var party = Create(type, code: "P-1");

        party.UpdateDetails(
            " New Name ", null, "new@mail.com", " Alex ", "TAX-9", 250m, null);

        Assert.Equal("P-1", party.Code);
        Assert.Equal("New Name", party.Name);
        Assert.Null(party.Phone);
        Assert.Equal("new@mail.com", party.Email);
        Assert.Equal("Alex", party.Address);
        Assert.Equal("TAX-9", party.TaxNumber);
        Assert.Equal(250m, party.CreditLimit);
        Assert.Null(party.Notes);
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public void UpdateDetails_WithInvalidValue_ShouldThrowAndChangeNothing(
        PartyType type)
    {
        var party = Create(type, name: "Ahmed", email: "ahmed@example.com");

        Assert.Throws<ArgumentException>(() => party.UpdateDetails(
            "Changed Name", "0111", "not-an-email", null, null, 5m, null));

        Assert.Equal("Ahmed", party.Name);
        Assert.Equal("ahmed@example.com", party.Email);
        Assert.Equal(1000m, party.CreditLimit);
    }

    // ---------- Active / Archive ----------

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public void SetActive_ShouldToggleActiveFlagOnly(PartyType type)
    {
        var party = Create(type);

        party.SetActive(false);

        Assert.False(party.IsActive);
        Assert.False(party.IsArchived);

        party.SetActive(true);

        Assert.True(party.IsActive);
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public void ArchiveAndRestore_ShouldToggleArchivedFlagOnly(PartyType type)
    {
        var party = Create(type);

        party.Archive();

        Assert.True(party.IsArchived);
        Assert.True(party.IsActive);

        party.Restore();

        Assert.False(party.IsArchived);
    }

    // ---------- Helpers ----------

    private static Party Create(
        PartyType type,
        string code = "C-001",
        string name = "Ahmed Store",
        string? phone = "0100000000",
        string? email = "ahmed@example.com",
        string? address = "Cairo",
        string? taxNumber = "123-456",
        decimal creditLimit = 1000m,
        string? notes = "VIP")
    {
        return type == PartyType.Customer
            ? new Customer(code, name, phone, email, address, taxNumber, creditLimit, notes)
            : new Supplier(code, name, phone, email, address, taxNumber, creditLimit, notes);
    }
}
