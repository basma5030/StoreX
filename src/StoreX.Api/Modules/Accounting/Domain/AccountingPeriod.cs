using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Domain;

public sealed class AccountingPeriod : AuditableEntity
{
    public const int NameMaxLength = 100;
    public const int ClosedByMaxLength = 100;

    public string Name { get; private set; } = string.Empty;
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public PeriodStatus Status { get; private set; } = PeriodStatus.Open;
    public DateTime? ClosedAtUtc { get; private set; }
    public string? ClosedBy { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    private AccountingPeriod() { }

    public AccountingPeriod(string name, DateOnly startDate, DateOnly endDate)
    {
        Name = NormalizeName(name);
        ValidateDates(startDate, endDate);

        StartDate = startDate;
        EndDate = endDate;
    }

    public bool IsOpen => Status == PeriodStatus.Open;

    public bool Contains(DateOnly date)
    {
        return date >= StartDate && date <= EndDate;
    }

    public void UpdateDetails(string name, DateOnly startDate, DateOnly endDate)
    {
        EnsureOpen();

        var normalizedName = NormalizeName(name);
        ValidateDates(startDate, endDate);

        Name = normalizedName;
        StartDate = startDate;
        EndDate = endDate;
    }

    public void Close(DateTime closedAtUtc, string? closedBy)
    {
        EnsureOpen();

        var normalizedClosedBy = string.IsNullOrWhiteSpace(closedBy)
            ? null
            : closedBy.Trim();

        if (normalizedClosedBy?.Length > ClosedByMaxLength)
            throw new ArgumentException(
                $"ClosedBy cannot exceed {ClosedByMaxLength} characters.",
                nameof(closedBy));

        Status = PeriodStatus.Closed;
        ClosedAtUtc = closedAtUtc;
        ClosedBy = normalizedClosedBy;
    }

    public void Reopen()
    {
        if (IsOpen)
            throw new InvalidOperationException("The period is already open.");

        Status = PeriodStatus.Open;
        ClosedAtUtc = null;
        ClosedBy = null;
    }

    private void EnsureOpen()
    {
        if (!IsOpen)
            throw new InvalidOperationException("The period is closed.");
    }

    private static string NormalizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException(
                "Period name cannot be empty.", nameof(name));

        var normalizedName = name.Trim();

        if (normalizedName.Length > NameMaxLength)
            throw new ArgumentException(
                $"Period name cannot exceed {NameMaxLength} characters.",
                nameof(name));

        return normalizedName;
    }

    private static void ValidateDates(DateOnly startDate, DateOnly endDate)
    {
        if (startDate > endDate)
            throw new ArgumentException(
                "Period start date must be on or before its end date.",
                nameof(startDate));
    }
}
