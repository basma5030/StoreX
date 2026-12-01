namespace StoreX.Api.Modules.Treasury.Domain;

/// <summary>Money in from a customer, into a cashbox or a bank account.</summary>
public sealed class Receipt : TreasuryDocument
{
    public Guid BranchId { get; private set; }
    public TreasuryAccountType TreasuryAccountType { get; private set; }
    public Guid TreasuryAccountId { get; private set; }
    public Guid CustomerId { get; private set; }

    private Receipt() { }

    public Receipt(
        string number,
        Guid branchId,
        DateOnly date,
        TreasuryAccountType treasuryAccountType,
        Guid treasuryAccountId,
        Guid customerId,
        decimal amount,
        string? description = null)
        : base(number, date, amount, description)
    {
        RequireId(branchId, nameof(branchId));
        ValidateTreasuryAccount(treasuryAccountType, treasuryAccountId);
        RequireId(customerId, nameof(customerId));

        BranchId = branchId;
        TreasuryAccountType = treasuryAccountType;
        TreasuryAccountId = treasuryAccountId;
        CustomerId = customerId;
    }

    public void UpdateDraft(
        DateOnly date,
        TreasuryAccountType treasuryAccountType,
        Guid treasuryAccountId,
        Guid customerId,
        decimal amount,
        string? description)
    {
        EnsureDraft();

        // Validate everything first so a failure changes nothing.
        var common = NormalizeCommon(date, amount, description);
        ValidateTreasuryAccount(treasuryAccountType, treasuryAccountId);
        RequireId(customerId, nameof(customerId));

        ApplyCommon(common);
        TreasuryAccountType = treasuryAccountType;
        TreasuryAccountId = treasuryAccountId;
        CustomerId = customerId;
    }
}
