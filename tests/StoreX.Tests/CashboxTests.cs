using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Tests;

public class CashboxTests
{
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid AccountId = Guid.NewGuid();

    [Fact]
    public void Create_ShouldNormalizeValuesAndStartActive()
    {
        var cashbox = new Cashbox("  cb-001 ", "  Main Cashbox ", BranchId, AccountId);

        Assert.NotEqual(Guid.Empty, cashbox.Id);
        Assert.Equal("CB-001", cashbox.Code);
        Assert.Equal("Main Cashbox", cashbox.Name);
        Assert.Equal(BranchId, cashbox.BranchId);
        Assert.Equal(AccountId, cashbox.AccountId);
        Assert.True(cashbox.IsActive);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankCode_ShouldThrow(string code)
    {
        Assert.Throws<ArgumentException>(
            () => new Cashbox(code, "Main", BranchId, AccountId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankName_ShouldThrow(string name)
    {
        Assert.Throws<ArgumentException>(
            () => new Cashbox("CB-001", name, BranchId, AccountId));
    }

    [Fact]
    public void Create_WithTooLongCode_ShouldThrow()
    {
        var code = new string('A', Cashbox.CodeMaxLength + 1);

        Assert.Throws<ArgumentException>(
            () => new Cashbox(code, "Main", BranchId, AccountId));
    }

    [Fact]
    public void Create_WithTooLongName_ShouldThrow()
    {
        var name = new string('A', Cashbox.NameMaxLength + 1);

        Assert.Throws<ArgumentException>(
            () => new Cashbox("CB-001", name, BranchId, AccountId));
    }

    [Fact]
    public void Create_WithEmptyBranchId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(
            () => new Cashbox("CB-001", "Main", Guid.Empty, AccountId));
    }

    [Fact]
    public void Create_WithEmptyAccountId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(
            () => new Cashbox("CB-001", "Main", BranchId, Guid.Empty));
    }

    [Fact]
    public void UpdateDetails_ShouldChangeTheNameOnly()
    {
        var cashbox = new Cashbox("CB-001", "Main", BranchId, AccountId);

        cashbox.UpdateDetails("  New Name ");

        Assert.Equal("New Name", cashbox.Name);
        Assert.Equal("CB-001", cashbox.Code);
        Assert.Equal(BranchId, cashbox.BranchId);
        Assert.Equal(AccountId, cashbox.AccountId);
    }

    [Fact]
    public void UpdateDetails_WithBlankName_ShouldThrowAndKeepTheOldName()
    {
        var cashbox = new Cashbox("CB-001", "Main", BranchId, AccountId);

        Assert.Throws<ArgumentException>(() => cashbox.UpdateDetails("  "));

        Assert.Equal("Main", cashbox.Name);
    }

    [Fact]
    public void SetActive_ShouldToggleTheFlag()
    {
        var cashbox = new Cashbox("CB-001", "Main", BranchId, AccountId);

        cashbox.SetActive(false);
        Assert.False(cashbox.IsActive);

        cashbox.SetActive(true);
        Assert.True(cashbox.IsActive);
    }
}
