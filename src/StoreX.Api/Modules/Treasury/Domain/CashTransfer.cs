namespace StoreX.Api.Modules.Treasury.Domain;

/// <summary>Money moved from one cashbox to another cashbox.</summary>
public sealed class CashTransfer : TreasuryDocument
{
    public Guid FromCashboxId { get; private set; }
    public Guid ToCashboxId { get; private set; }

    private CashTransfer() { }

    public CashTransfer(
        string number,
        DateOnly date,
        Guid fromCashboxId,
        Guid toCashboxId,
        decimal amount,
        string? description = null)
        : base(number, date, amount, description)
    {
        ValidateCashboxes(fromCashboxId, toCashboxId);

        FromCashboxId = fromCashboxId;
        ToCashboxId = toCashboxId;
    }

    public void UpdateDraft(
        DateOnly date,
        Guid fromCashboxId,
        Guid toCashboxId,
        decimal amount,
        string? description)
    {
        EnsureDraft();

        // Validate everything first so a failure changes nothing.
        var common = NormalizeCommon(date, amount, description);
        ValidateCashboxes(fromCashboxId, toCashboxId);

        ApplyCommon(common);
        FromCashboxId = fromCashboxId;
        ToCashboxId = toCashboxId;
    }

    private static void ValidateCashboxes(Guid fromCashboxId, Guid toCashboxId)
    {
        RequireId(fromCashboxId, nameof(fromCashboxId));
        RequireId(toCashboxId, nameof(toCashboxId));

        if (fromCashboxId == toCashboxId)
            throw new ArgumentException(
                "A transfer must be between two different cashboxes.",
                nameof(toCashboxId));
    }
}
