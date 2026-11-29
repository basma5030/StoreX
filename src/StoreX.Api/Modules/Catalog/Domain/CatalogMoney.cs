namespace StoreX.Api.Modules.Catalog.Domain;

internal static class CatalogMoney
{
    // SQL Server decimal(18,2): 16 integer digits and 2 fractional digits.
    public const decimal MaximumAmount = 9999999999999999.99m;

    public static bool IsValidAmount(decimal amount) =>
        amount > 0 &&
        amount <= MaximumAmount &&
        decimal.Round(amount, 2) == amount;

    public static void ValidateAmount(decimal amount, string parameterName)
    {
        if (!IsValidAmount(amount))
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                $"Amount must be greater than zero, have no more than two decimal places, and not exceed {MaximumAmount}.");
        }
    }
}
