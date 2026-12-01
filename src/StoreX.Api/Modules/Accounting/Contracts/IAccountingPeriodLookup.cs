namespace StoreX.Api.Modules.Accounting.Contracts;

/// <summary>
/// Read-only lookup of accounting periods, used when posting
/// to find the period that contains an entry date.
/// </summary>
public interface IAccountingPeriodLookup
{
    /// <summary>
    /// Returns the period that contains the given date,
    /// or null when no period covers it.
    /// </summary>
    Task<AccountingPeriodLookupResponse?> FindByDateAsync(
        DateOnly date,
        CancellationToken cancellationToken = default);
}

public sealed record AccountingPeriodLookupResponse(
    Guid Id,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsOpen);
