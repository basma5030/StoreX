namespace StoreX.Api.Modules.Accounting.Contracts;

public sealed record AccountingPeriodResponse(
    Guid Id,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    DateTime? ClosedAtUtc,
    string? ClosedBy,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    string RowVersion);
