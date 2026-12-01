using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Domain;

public sealed class Account : AuditableEntity
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 150;
    public const int SystemKeyMaxLength = 50;

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public AccountType Type { get; private set; }
    public Guid? ParentId { get; private set; }
    public bool IsPostable { get; private set; }
    public bool IsActive { get; private set; } = true;
    public string? SystemKey { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    private Account() { }

    public Account(
        string code,
        string name,
        AccountType type,
        bool isPostable,
        Guid? parentId = null,
        string? systemKey = null)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Account code cannot be empty.", nameof(code));

        var normalizedCode = code.Trim().ToUpperInvariant();

        if (normalizedCode.Length > CodeMaxLength)
            throw new ArgumentException(
                $"Account code cannot exceed {CodeMaxLength} characters.", nameof(code));

        if (!Enum.IsDefined(type))
            throw new ArgumentException("Account type is not valid.", nameof(type));

        Code = normalizedCode;
        Name = NormalizeName(name);
        Type = type;
        IsPostable = isPostable;
        ParentId = parentId;
        SystemKey = NormalizeSystemKey(systemKey);

        if (ParentId == Id)
            throw new ArgumentException(
                "An account cannot be its own parent.", nameof(parentId));
    }

    public void UpdateDetails(string name, bool isPostable)
    {
        Name = NormalizeName(name);
        IsPostable = isPostable;
    }

    public void SetParent(Guid? parentId)
    {
        if (parentId == Id)
            throw new ArgumentException(
                "An account cannot be its own parent.", nameof(parentId));

        ParentId = parentId;
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
    }

    private static string NormalizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Account name cannot be empty.", nameof(name));

        var normalizedName = name.Trim();

        if (normalizedName.Length > NameMaxLength)
            throw new ArgumentException(
                $"Account name cannot exceed {NameMaxLength} characters.", nameof(name));

        return normalizedName;
    }

    private static string? NormalizeSystemKey(string? systemKey)
    {
        if (string.IsNullOrWhiteSpace(systemKey))
            return null;

        var normalizedKey = systemKey.Trim();

        if (!SystemAccountKeys.All.Contains(normalizedKey))
            throw new ArgumentException(
                $"'{normalizedKey}' is not a known system account key.",
                nameof(systemKey));

        return normalizedKey;
    }
}
