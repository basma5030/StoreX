using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Tests;

public class BankAccountTests
{
    private static readonly Guid AccountId = Guid.NewGuid();

    [Fact]
    public void Create_ShouldNormalizeValuesAndStartActive()
    {
        var account = new BankAccount(
            "  ba-001 ", " Main Account ", " National Bank ", " 123456 ", AccountId);

        Assert.NotEqual(Guid.Empty, account.Id);
        Assert.Equal("BA-001", account.Code);
        Assert.Equal("Main Account", account.Name);
        Assert.Equal("National Bank", account.BankName);
        Assert.Equal("123456", account.AccountNumber);
        Assert.Equal(AccountId, account.AccountId);
        Assert.True(account.IsActive);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankCode_ShouldThrow(string code)
    {
        Assert.Throws<ArgumentException>(
            () => new BankAccount(code, "Main", "Bank", "123", AccountId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankName_ShouldThrow(string name)
    {
        Assert.Throws<ArgumentException>(
            () => new BankAccount("BA-001", name, "Bank", "123", AccountId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankBankName_ShouldThrow(string bankName)
    {
        Assert.Throws<ArgumentException>(
            () => new BankAccount("BA-001", "Main", bankName, "123", AccountId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankAccountNumber_ShouldThrow(string accountNumber)
    {
        Assert.Throws<ArgumentException>(
            () => new BankAccount("BA-001", "Main", "Bank", accountNumber, AccountId));
    }

    [Fact]
    public void Create_WithTooLongCode_ShouldThrow()
    {
        var code = new string('A', BankAccount.CodeMaxLength + 1);

        Assert.Throws<ArgumentException>(
            () => new BankAccount(code, "Main", "Bank", "123", AccountId));
    }

    [Fact]
    public void Create_WithEmptyAccountId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(
            () => new BankAccount("BA-001", "Main", "Bank", "123", Guid.Empty));
    }

    [Fact]
    public void UpdateDetails_ShouldChangeTheDetailsAndKeepTheCode()
    {
        var account = new BankAccount("BA-001", "Main", "Bank", "123", AccountId);

        account.UpdateDetails(" New Name ", " New Bank ", " 999 ");

        Assert.Equal("BA-001", account.Code);
        Assert.Equal("New Name", account.Name);
        Assert.Equal("New Bank", account.BankName);
        Assert.Equal("999", account.AccountNumber);
        Assert.Equal(AccountId, account.AccountId);
    }

    [Fact]
    public void UpdateDetails_WithInvalidValue_ShouldThrowAndChangeNothing()
    {
        var account = new BankAccount("BA-001", "Main", "Bank", "123", AccountId);

        Assert.Throws<ArgumentException>(
            () => account.UpdateDetails("Changed", "New Bank", "  "));

        Assert.Equal("Main", account.Name);
        Assert.Equal("Bank", account.BankName);
        Assert.Equal("123", account.AccountNumber);
    }

    [Fact]
    public void SetActive_ShouldToggleTheFlag()
    {
        var account = new BankAccount("BA-001", "Main", "Bank", "123", AccountId);

        account.SetActive(false);
        Assert.False(account.IsActive);

        account.SetActive(true);
        Assert.True(account.IsActive);
    }
}
