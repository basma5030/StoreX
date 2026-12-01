using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Parties.Domain;

/// <summary>
/// Shared data and rules of a customer or a supplier.
/// The base class is not mapped by EF; each concrete type has its own table.
/// </summary>
public abstract class Party : AuditableEntity
{
    public const int CodeMaxLength = 30;
    public const int NameMaxLength = 200;
    public const int PhoneMaxLength = 30;
    public const int EmailMaxLength = 200;
    public const int AddressMaxLength = 300;
    public const int TaxNumberMaxLength = 50;
    public const int NotesMaxLength = 1000;

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? Address { get; private set; }
    public string? TaxNumber { get; private set; }

    /// <summary>0 means cash only. This is a stored field, not enforced here.</summary>
    public decimal CreditLimit { get; private set; }

    public string? Notes { get; private set; }

    public bool IsActive { get; private set; } = true;
    public bool IsArchived { get; private set; }

    public abstract PartyType PartyType { get; }

    protected Party() { }

    protected Party(
        string code,
        string name,
        string? phone,
        string? email,
        string? address,
        string? taxNumber,
        decimal creditLimit,
        string? notes)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Party code cannot be empty.", nameof(code));

        var normalizedCode = code.Trim().ToUpperInvariant();

        if (normalizedCode.Length > CodeMaxLength)
            throw new ArgumentException(
                $"Party code cannot exceed {CodeMaxLength} characters.", nameof(code));

        var details = Normalize(
            name, phone, email, address, taxNumber, creditLimit, notes);

        Code = normalizedCode;
        Apply(details);
    }

    public void UpdateDetails(
        string name,
        string? phone,
        string? email,
        string? address,
        string? taxNumber,
        decimal creditLimit,
        string? notes)
    {
        // Validate everything first so a failure changes nothing.
        var details = Normalize(
            name, phone, email, address, taxNumber, creditLimit, notes);

        Apply(details);
    }

    public void SetActive(bool isActive)
    {
        IsActive = isActive;
    }

    public void Archive()
    {
        IsArchived = true;
    }

    public void Restore()
    {
        IsArchived = false;
    }

    private void Apply(Details details)
    {
        Name = details.Name;
        Phone = details.Phone;
        Email = details.Email;
        Address = details.Address;
        TaxNumber = details.TaxNumber;
        CreditLimit = details.CreditLimit;
        Notes = details.Notes;
    }

    private static Details Normalize(
        string name,
        string? phone,
        string? email,
        string? address,
        string? taxNumber,
        decimal creditLimit,
        string? notes)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Party name cannot be empty.", nameof(name));

        var normalizedName = name.Trim();
        var normalizedPhone = NormalizeOptional(phone);
        var normalizedEmail = NormalizeOptional(email);
        var normalizedAddress = NormalizeOptional(address);
        var normalizedTaxNumber = NormalizeOptional(taxNumber);
        var normalizedNotes = NormalizeOptional(notes);

        CheckLength(normalizedName, NameMaxLength, "Party name", nameof(name));
        CheckLength(normalizedPhone, PhoneMaxLength, "Party phone", nameof(phone));
        CheckLength(normalizedEmail, EmailMaxLength, "Party email", nameof(email));
        CheckLength(normalizedAddress, AddressMaxLength, "Party address", nameof(address));
        CheckLength(normalizedTaxNumber, TaxNumberMaxLength, "Party tax number", nameof(taxNumber));
        CheckLength(normalizedNotes, NotesMaxLength, "Party notes", nameof(notes));

        if (normalizedEmail is not null && !IsValidEmail(normalizedEmail))
            throw new ArgumentException("Party email is not valid.", nameof(email));

        if (creditLimit < 0)
            throw new ArgumentException(
                "Credit limit cannot be negative.", nameof(creditLimit));

        if (decimal.Round(creditLimit, 2) != creditLimit)
            throw new ArgumentException(
                "Credit limit cannot have more than 2 decimal places.",
                nameof(creditLimit));

        return new Details(
            normalizedName,
            normalizedPhone,
            normalizedEmail,
            normalizedAddress,
            normalizedTaxNumber,
            creditLimit,
            normalizedNotes);
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static void CheckLength(
        string? value, int maxLength, string label, string parameterName)
    {
        if (value is not null && value.Length > maxLength)
            throw new ArgumentException(
                $"{label} cannot exceed {maxLength} characters.", parameterName);
    }

    // Simple shape check: one '@' with text on both sides and no spaces.
    private static bool IsValidEmail(string email)
    {
        if (email.Any(char.IsWhiteSpace))
            return false;

        var at = email.IndexOf('@');

        return at > 0
            && at == email.LastIndexOf('@')
            && at < email.Length - 1;
    }

    private sealed record Details(
        string Name,
        string? Phone,
        string? Email,
        string? Address,
        string? TaxNumber,
        decimal CreditLimit,
        string? Notes);
}
