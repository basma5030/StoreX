using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Domain;

public sealed class BankAccount : AuditableEntity
{
    public const int CodeMaxLength = 30;
    public const int NameMaxLength = 150;
    public const int BankNameMaxLength = 150;
    public const int AccountNumberMaxLength = 50;

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string BankName { get; private set; } = string.Empty;
    public string AccountNumber { get; private set; } = string.Empty;

    /// <summary>The Accounting account used for this bank account. It never changes.</summary>
    public Guid AccountId { get; private set; }

    public bool IsActive { get; private set; } = true;

    private BankAccount() { }

    public BankAccount(
        string code,
        string name,
        string bankName,
        string accountNumber,
        Guid accountId)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Bank account code cannot be empty.", nameof(code));

        var normalizedCode = code.Trim().ToUpperInvariant();

        if (normalizedCode.Length > CodeMaxLength)
            throw new ArgumentException(
                $"Bank account code cannot exceed {CodeMaxLength} characters.", nameof(code));

        var details = Normalize(name, bankName, accountNumber);

        if (accountId == Guid.Empty)
            throw new ArgumentException("Account id is required.", nameof(accountId));

        Code = normalizedCode;
        Name = details.Name;
        BankName = details.BankName;
        AccountNumber = details.AccountNumber;
        AccountId = accountId;
    }

    public void UpdateDetails(string name, string bankName, string accountNumber)
    {
        // Validate everything first so a failure changes nothing.
        var details = Normalize(name, bankName, accountNumber);

        Name = details.Name;
        BankName = details.BankName;
        AccountNumber = details.AccountNumber;
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
    }

    private static (string Name, string BankName, string AccountNumber) Normalize(
        string name,
        string bankName,
        string accountNumber)
    {
        return (
            Required(name, "Bank account name", NameMaxLength, nameof(name)),
            Required(bankName, "Bank name", BankNameMaxLength, nameof(bankName)),
            Required(accountNumber, "Account number", AccountNumberMaxLength, nameof(accountNumber)));
    }

    private static string Required(
        string value, string label, int maxLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{label} cannot be empty.", parameterName);

        var normalized = value.Trim();

        if (normalized.Length > maxLength)
            throw new ArgumentException(
                $"{label} cannot exceed {maxLength} characters.", parameterName);

        return normalized;
    }
}
