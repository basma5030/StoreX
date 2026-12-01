namespace StoreX.Api.Modules.Accounting.Contracts;

public static class SystemAccountKeys
{
    public const string Cash = "Cash";
    public const string Bank = "Bank";
    public const string Receivables = "Receivables";
    public const string Payables = "Payables";
    public const string Sales = "Sales";
    public const string SalesReturns = "SalesReturns";
    public const string Purchases = "Purchases";
    public const string PurchaseReturns = "PurchaseReturns";
    public const string Inventory = "Inventory";
    public const string CostOfGoodsSold = "CostOfGoodsSold";

    public static readonly IReadOnlyList<string> All =
    [
        Cash,
        Bank,
        Receivables,
        Payables,
        Sales,
        SalesReturns,
        Purchases,
        PurchaseReturns,
        Inventory,
        CostOfGoodsSold
    ];
}
