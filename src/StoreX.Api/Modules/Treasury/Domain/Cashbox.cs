using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Domain;

public sealed class Cashbox : AuditableEntity
{
    public const int CodeMaxLength = 30;
    public const int NameMaxLength = 150;

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;

    /// <summary>The branch that owns this cashbox. It never changes.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>The Accounting account used for this cashbox. It never changes.</summary>
    public Guid AccountId { get; private set; }

    public bool IsActive { get; private set; } = true;

    private Cashbox() { }

    public Cashbox(string code, string name, Guid branchId, Guid accountId)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Cashbox code cannot be empty.", nameof(code));

        var normalizedCode = code.Trim().ToUpperInvariant();

        if (normalizedCode.Length > CodeMaxLength)
            throw new ArgumentException(
                $"Cashbox code cannot exceed {CodeMaxLength} characters.", nameof(code));

        var normalizedName = NormalizeName(name);

        if (branchId == Guid.Empty)
            throw new ArgumentException("Branch id is required.", nameof(branchId));

        if (accountId == Guid.Empty)
            throw new ArgumentException("Account id is required.", nameof(accountId));

        Code = normalizedCode;
        Name = normalizedName;
        BranchId = branchId;
        AccountId = accountId;
    }

    public void UpdateDetails(string name)
    {
        Name = NormalizeName(name);
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
    }

    private static string NormalizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Cashbox name cannot be empty.", nameof(name));

        var normalized = name.Trim();

        if (normalized.Length > NameMaxLength)
            throw new ArgumentException(
                $"Cashbox name cannot exceed {NameMaxLength} characters.", nameof(name));

        return normalized;
    }
}
