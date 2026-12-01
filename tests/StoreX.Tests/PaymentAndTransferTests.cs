using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Tests;

public class PaymentAndTransferTests
{
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid CashboxId = Guid.NewGuid();
    private static readonly Guid SupplierId = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 1, 15);

    // ---------- Payment ----------

    [Fact]
    public void Payment_Create_ShouldNormalizeValuesAndStartAsDraft()
    {
        var payment = new Payment(
            " pay-001 ", BranchId, Today,
            TreasuryAccountType.BankAccount, CashboxId, SupplierId,
            900m, " Invoice 12 ");

        Assert.Equal("PAY-001", payment.Number);
        Assert.Equal(BranchId, payment.BranchId);
        Assert.Equal(TreasuryAccountType.BankAccount, payment.TreasuryAccountType);
        Assert.Equal(SupplierId, payment.SupplierId);
        Assert.Equal(900m, payment.Amount);
        Assert.Equal("Invoice 12", payment.Description);
        Assert.Equal(DocumentStatus.Draft, payment.Status);
    }

    [Fact]
    public void Payment_Create_WithEmptySupplierId_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() => new Payment(
            "PAY-001", BranchId, Today,
            TreasuryAccountType.Cashbox, CashboxId, Guid.Empty, 10m));
    }

    [Fact]
    public void Payment_UpdateDraft_ShouldChangeTheFields()
    {
        var payment = NewPayment();
        var otherSupplierId = Guid.NewGuid();

        payment.UpdateDraft(
            new DateOnly(2026, 3, 1),
            TreasuryAccountType.BankAccount,
            Guid.NewGuid(),
            otherSupplierId,
            55m,
            "Changed");

        Assert.Equal(new DateOnly(2026, 3, 1), payment.Date);
        Assert.Equal(otherSupplierId, payment.SupplierId);
        Assert.Equal(55m, payment.Amount);
        Assert.Equal("Changed", payment.Description);
    }

    [Fact]
    public void Payment_ConfirmThenReverse_ShouldFollowTheLifeCycle()
    {
        var payment = NewPayment();
        var entryId = Guid.NewGuid();
        var reversalId = Guid.NewGuid();

        payment.Confirm(entryId, DateTime.UtcNow);
        Assert.Equal(DocumentStatus.Confirmed, payment.Status);

        payment.Reverse(reversalId, "Wrong supplier", DateTime.UtcNow);

        Assert.Equal(DocumentStatus.Reversed, payment.Status);
        Assert.Equal(entryId, payment.JournalEntryId);
        Assert.Equal(reversalId, payment.ReversalJournalEntryId);
    }

    // ---------- CashTransfer ----------

    [Fact]
    public void Transfer_Create_ShouldNormalizeValuesAndStartAsDraft()
    {
        var from = Guid.NewGuid();
        var to = Guid.NewGuid();

        var transfer = new CashTransfer(
            " trf-001 ", Today, from, to, 300m, " Daily cash ");

        Assert.Equal("TRF-001", transfer.Number);
        Assert.Equal(from, transfer.FromCashboxId);
        Assert.Equal(to, transfer.ToCashboxId);
        Assert.Equal(300m, transfer.Amount);
        Assert.Equal("Daily cash", transfer.Description);
        Assert.Equal(DocumentStatus.Draft, transfer.Status);
    }

    [Fact]
    public void Transfer_Create_BetweenTheSameCashbox_ShouldThrow()
    {
        var cashbox = Guid.NewGuid();

        Assert.Throws<ArgumentException>(
            () => new CashTransfer("TRF-001", Today, cashbox, cashbox, 10m));
    }

    [Fact]
    public void Transfer_Create_WithEmptyFromCashbox_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() => new CashTransfer(
            "TRF-001", Today, Guid.Empty, Guid.NewGuid(), 10m));
    }

    [Fact]
    public void Transfer_Create_WithEmptyToCashbox_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() => new CashTransfer(
            "TRF-001", Today, Guid.NewGuid(), Guid.Empty, 10m));
    }

    [Fact]
    public void Transfer_Create_WithZeroAmount_ShouldThrow()
    {
        Assert.Throws<ArgumentException>(() => new CashTransfer(
            "TRF-001", Today, Guid.NewGuid(), Guid.NewGuid(), 0m));
    }

    [Fact]
    public void Transfer_UpdateDraft_ShouldChangeTheFieldsAndKeepTheNumber()
    {
        var transfer = NewTransfer();
        var from = Guid.NewGuid();
        var to = Guid.NewGuid();

        transfer.UpdateDraft(new DateOnly(2026, 2, 2), from, to, 80m, null);

        Assert.Equal("TRF-001", transfer.Number);
        Assert.Equal(new DateOnly(2026, 2, 2), transfer.Date);
        Assert.Equal(from, transfer.FromCashboxId);
        Assert.Equal(to, transfer.ToCashboxId);
        Assert.Equal(80m, transfer.Amount);
    }

    [Fact]
    public void Transfer_UpdateDraft_WhenConfirmed_ShouldThrow()
    {
        var transfer = NewTransfer();
        transfer.Confirm(Guid.NewGuid(), DateTime.UtcNow);

        Assert.Throws<InvalidOperationException>(() => transfer.UpdateDraft(
            Today, Guid.NewGuid(), Guid.NewGuid(), 5m, null));
    }

    [Fact]
    public void Transfer_ConfirmThenReverse_ShouldFollowTheLifeCycle()
    {
        var transfer = NewTransfer();
        var entryId = Guid.NewGuid();
        var reversalId = Guid.NewGuid();

        transfer.Confirm(entryId, DateTime.UtcNow);
        transfer.Reverse(reversalId, "Wrong amount", DateTime.UtcNow);

        Assert.Equal(DocumentStatus.Reversed, transfer.Status);
        Assert.Equal(entryId, transfer.JournalEntryId);
        Assert.Equal(reversalId, transfer.ReversalJournalEntryId);
        Assert.Equal("Wrong amount", transfer.ReversalReason);
    }

    // ---------- Helpers ----------

    private static Payment NewPayment()
    {
        return new Payment(
            "PAY-001", BranchId, Today,
            TreasuryAccountType.Cashbox, CashboxId, SupplierId,
            100m, "Invoice");
    }

    private static CashTransfer NewTransfer()
    {
        return new CashTransfer(
            "TRF-001", Today, Guid.NewGuid(), Guid.NewGuid(), 100m, "Cash");
    }
}
