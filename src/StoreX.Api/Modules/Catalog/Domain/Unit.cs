using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Domain;

public sealed class Unit : AuditableEntity, ISoftDeletable
{
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public string? DeletedBy { get; set; }

    private Unit() { }

    public Unit(string code, string name)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Unit code cannot be empty.", nameof(code));

        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Unit name cannot be empty.", nameof(name));

        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();

        ValidateLengths();
    }

    public void UpdateDetails(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Unit name cannot be empty.", nameof(name));

        Name = name.Trim();

        if (Name.Length > 150)
        {
            throw new ArgumentException("Unit name cannot exceed 150 characters.", nameof(name));
        }
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
    }

    private void ValidateLengths()
    {
        if (Code.Length > 20)
        {
            throw new ArgumentException("Unit code cannot exceed 20 characters.");
        }

        if (Name.Length > 150)
        {
            throw new ArgumentException("Unit name cannot exceed 150 characters.");
        }
    }
}
