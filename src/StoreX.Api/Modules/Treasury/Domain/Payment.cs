namespace StoreX.Api.Modules.Treasury.Domain;

/// <summary>Money out to a supplier, from a cashbox or a bank account.</summary>
public sealed class Payment : TreasuryDocument
{
    public Guid BranchId { get; private set; }
    public TreasuryAccountType TreasuryAccountType { get; private set; }
    public Guid TreasuryAccountId { get; private set; }
    public Guid SupplierId { get; private set; }

    private Payment() { }

    public Payment(
        string number,
        Guid branchId,
        DateOnly date,
        TreasuryAccountType treasuryAccountType,
        Guid treasuryAccountId,
        Guid supplierId,
        decimal amount,
        string? description = null)
        : base(number, date, amount, description)
    {
        RequireId(branchId, nameof(branchId));
        ValidateTreasuryAccount(treasuryAccountType, treasuryAccountId);
        RequireId(supplierId, nameof(supplierId));

        BranchId = branchId;
        TreasuryAccountType = treasuryAccountType;
        TreasuryAccountId = treasuryAccountId;
        SupplierId = supplierId;
    }

    public void UpdateDraft(
        DateOnly date,
        TreasuryAccountType treasuryAccountType,
        Guid treasuryAccountId,
        Guid supplierId,
        decimal amount,
        string? description)
    {
        EnsureDraft();

        // Validate everything first so a failure changes nothing.
        var common = NormalizeCommon(date, amount, description);
        ValidateTreasuryAccount(treasuryAccountType, treasuryAccountId);
        RequireId(supplierId, nameof(supplierId));

        ApplyCommon(common);
        TreasuryAccountType = treasuryAccountType;
        TreasuryAccountId = treasuryAccountId;
        SupplierId = supplierId;
    }
}
