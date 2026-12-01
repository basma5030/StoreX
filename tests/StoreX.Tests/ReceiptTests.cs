using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Tests;

public class ReceiptTests
{
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid CashboxId = Guid.NewGuid();
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 1, 15);

    // ---------- Creation ----------

    [Fact]
    public void Create_ShouldNormalizeValuesAndStartAsDraft()
    {
        var receipt = new Receipt(
            " rct-001 ", BranchId, Today,
            TreasuryAccountType.Cashbox, CashboxId, CustomerId,
            250.50m, "  First payment  ");

        Assert.NotEqual(Guid.Empty, receipt.Id);
        Assert.Equal("RCT-001", receipt.Number);
        Assert.Equal(BranchId, receipt.BranchId);
        Assert.Equal(Today, receipt.Date);
        Assert.Equal(TreasuryAccountType.Cashbox, receipt.TreasuryAccountType);
        Assert.Equal(CashboxId, receipt.TreasuryAccountId);
        Assert.Equal(CustomerId, receipt.CustomerId);
        Assert.Equal(250.50m, receipt.Amount);
        Assert.Equal("First payment", receipt.Description);
        Assert.Equal(DocumentStatus.Draft, receipt.Status);
        Assert.Null(receipt.JournalEntryId);
        Assert.Null(receipt.ReversalJournalEntryId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankNumber_ShouldThrow(string number)
    {
        Assert.Throws<ArgumentException>(() => Create(number: number));
    }

    [Fact]
    public void Create_WithTooLongNumber_ShouldThrow()
    {
        var number = new string('A', TreasuryDocument.NumberMaxLength + 1);

        Assert.Throws<ArgumentException>(() => Create(number: number));
    }

    [Fact]
    public void Create_WithoutDate_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() => Create(date: DateOnly.MinValue));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Create_WithZeroOrNegativeAmount_ShouldThrow(double amount)
    {
        Assert.Throws<ArgumentException>(() => Create(amount: (decimal)amount));
    }

    [Fact]
    public void Create_WithMoreThanTwoDecimals_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() => Create(amount: 10.005m));
    }

    [Fact]
    public void Create_WithTooLongDescription_ShouldThrow()
    {
        var description = new string('A', TreasuryDocument.DescriptionMaxLength + 1);

        Assert.Throws<ArgumentException>(() => Create(description: description));
    }

    [Fact]
    public void Create_WithEmptyBranchId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() => Create(branchId: Guid.Empty));
    }

    [Fact]
    public void Create_WithEmptyTreasuryAccountId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(
            () => Create(treasuryAccountId: Guid.Empty));
    }

    [Fact]
    public void Create_WithEmptyCustomerId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() => Create(customerId: Guid.Empty));
    }

    [Fact]
    public void Create_WithUndefinedTreasuryAccountType_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(
            () => Create(type: (TreasuryAccountType)99));
    }

    // ---------- UpdateDraft ----------

    [Fact]
    public void UpdateDraft_ShouldChangeTheFieldsAndKeepNumberAndBranch()
    {
        var receipt = Create();
        var bankAccountId = Guid.NewGuid();
        var otherCustomerId = Guid.NewGuid();

        receipt.UpdateDraft(
            new DateOnly(2026, 2, 1),
            TreasuryAccountType.BankAccount,
            bankAccountId,
            otherCustomerId,
            75m,
            null);

        Assert.Equal("RCT-001", receipt.Number);
        Assert.Equal(BranchId, receipt.BranchId);
        Assert.Equal(new DateOnly(2026, 2, 1), receipt.Date);
        Assert.Equal(TreasuryAccountType.BankAccount, receipt.TreasuryAccountType);
        Assert.Equal(bankAccountId, receipt.TreasuryAccountId);
        Assert.Equal(otherCustomerId, receipt.CustomerId);
        Assert.Equal(75m, receipt.Amount);
        Assert.Null(receipt.Description);
    }

    [Fact]
    public void UpdateDraft_WithInvalidValue_ShouldThrowAndChangeNothing()
    {
        var receipt = Create(amount: 100m);

        Assert.Throws<ArgumentException>(() => receipt.UpdateDraft(
            Today, TreasuryAccountType.Cashbox, CashboxId, Guid.Empty, 5m, "New"));

        Assert.Equal(100m, receipt.Amount);
        Assert.Equal(CustomerId, receipt.CustomerId);
        Assert.Equal("First payment", receipt.Description);
    }

    [Fact]
    public void UpdateDraft_WhenConfirmed_ShouldThrow()
    {
        var receipt = Create();
        receipt.Confirm(Guid.NewGuid(), DateTime.UtcNow);

        Assert.Throws<InvalidOperationException>(() => receipt.UpdateDraft(
            Today, TreasuryAccountType.Cashbox, CashboxId, CustomerId, 5m, null));
    }

    // ---------- Confirm ----------

    [Fact]
    public void Confirm_ShouldMoveTheDraftToConfirmedAndLinkTheEntry()
    {
        var receipt = Create();
        var entryId = Guid.NewGuid();
        var at = new DateTime(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc);

        receipt.Confirm(entryId, at);

        Assert.Equal(DocumentStatus.Confirmed, receipt.Status);
        Assert.Equal(entryId, receipt.JournalEntryId);
        Assert.Equal(at, receipt.ConfirmedAtUtc);
    }

    [Fact]
    public void Confirm_Twice_ShouldThrow()
    {
        var receipt = Create();
        receipt.Confirm(Guid.NewGuid(), DateTime.UtcNow);

        Assert.Throws<InvalidOperationException>(
            () => receipt.Confirm(Guid.NewGuid(), DateTime.UtcNow));
    }

    [Fact]
    public void Confirm_WithEmptyEntryId_ShouldThrowAndStayDraft()
    {
        var receipt = Create();

        Assert.Throws<ArgumentException>(
            () => receipt.Confirm(Guid.Empty, DateTime.UtcNow));

        Assert.Equal(DocumentStatus.Draft, receipt.Status);
        Assert.Null(receipt.JournalEntryId);
    }

    // ---------- Reverse ----------

    [Fact]
    public void Reverse_ShouldMoveTheConfirmedReceiptToReversed()
    {
        var receipt = Create();
        var entryId = Guid.NewGuid();
        receipt.Confirm(entryId, DateTime.UtcNow);

        var reversalId = Guid.NewGuid();
        var at = new DateTime(2026, 1, 20, 9, 0, 0, DateTimeKind.Utc);

        receipt.Reverse(reversalId, "  Entered by mistake  ", at);

        Assert.Equal(DocumentStatus.Reversed, receipt.Status);
        Assert.Equal(entryId, receipt.JournalEntryId);
        Assert.Equal(reversalId, receipt.ReversalJournalEntryId);
        Assert.Equal(at, receipt.ReversedAtUtc);
        Assert.Equal("Entered by mistake", receipt.ReversalReason);
    }

    [Fact]
    public void Reverse_WhenDraft_ShouldThrow()
    {
        var receipt = Create();

        Assert.Throws<InvalidOperationException>(
            () => receipt.Reverse(Guid.NewGuid(), "Reason", DateTime.UtcNow));
    }

    [Fact]
    public void Reverse_Twice_ShouldThrow()
    {
        var receipt = Create();
        receipt.Confirm(Guid.NewGuid(), DateTime.UtcNow);
        receipt.Reverse(Guid.NewGuid(), "Reason", DateTime.UtcNow);

        Assert.Throws<InvalidOperationException>(
            () => receipt.Reverse(Guid.NewGuid(), "Again", DateTime.UtcNow));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Reverse_WithBlankReason_ShouldThrowAndStayConfirmed(string reason)
    {
        var receipt = Create();
        receipt.Confirm(Guid.NewGuid(), DateTime.UtcNow);

        Assert.Throws<ArgumentException>(
            () => receipt.Reverse(Guid.NewGuid(), reason, DateTime.UtcNow));

        Assert.Equal(DocumentStatus.Confirmed, receipt.Status);
        Assert.Null(receipt.ReversalJournalEntryId);
    }

    [Fact]
    public void Reverse_WithTooLongReason_ShouldThrow()
    {
        var receipt = Create();
        receipt.Confirm(Guid.NewGuid(), DateTime.UtcNow);

        var reason = new string('A', TreasuryDocument.ReversalReasonMaxLength + 1);

        Assert.Throws<ArgumentException>(
            () => receipt.Reverse(Guid.NewGuid(), reason, DateTime.UtcNow));
    }

    // ---------- Helpers ----------

    private static Receipt Create(
        string number = "RCT-001",
        Guid? branchId = null,
        DateOnly? date = null,
        TreasuryAccountType type = TreasuryAccountType.Cashbox,
        Guid? treasuryAccountId = null,
        Guid? customerId = null,
        decimal amount = 100m,
        string? description = "First payment")
    {
        return new Receipt(
            number,
            branchId ?? BranchId,
            date ?? Today,
            type,
            treasuryAccountId ?? CashboxId,
            customerId ?? CustomerId,
            amount,
            description);
    }
}
