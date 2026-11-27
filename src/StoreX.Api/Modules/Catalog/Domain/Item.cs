using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Domain;

public sealed class Item : AuditableEntity, ISoftDeletable
{
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;

    
    public Guid CategoryId { get; private set; }
    public Guid UnitId { get; private set; }

    public bool IsActive { get; private set; } = true;

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public string? DeletedBy { get; set; }

    private Item() { }

    public Item(string code, string name, Guid categoryId, Guid unitId)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new ArgumentException("Item code cannot be empty.", nameof(code));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Item name cannot be empty.", nameof(name));
        }

        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("Category ID cannot be empty.", nameof(categoryId));
        }

        if (unitId == Guid.Empty)
        {
            throw new ArgumentException("Unit ID cannot be empty.", nameof(unitId));
        }

        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        CategoryId = categoryId;
        UnitId = unitId;

        ValidateLengths();
    }

    public void UpdateDetails(string name, Guid categoryId, Guid unitId)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Item name cannot be empty.", nameof(name));
        }

        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("Category ID cannot be empty.", nameof(categoryId));
        }

        if (unitId == Guid.Empty)
        {
            throw new ArgumentException("Unit ID cannot be empty.", nameof(unitId));
        }

        Name = name.Trim();
        CategoryId = categoryId;
        UnitId = unitId;

        if (Name.Length > 200)
        {
            throw new ArgumentException("Item name cannot exceed 200 characters.", nameof(name));
        }
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
    }

    private void ValidateLengths()
    {
        if (Code.Length > 50)
        {
            throw new ArgumentException("Item code cannot exceed 50 characters.");
        }

        if (Name.Length > 200)
        {
            throw new ArgumentException("Item name cannot exceed 200 characters.");
        }
    }
}
