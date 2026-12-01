namespace StoreX.Api.Modules.Accounting.Contracts;

public sealed record UpdateAccountingPeriodRequest(
    string? Name,
    DateOnly? StartDate,
    DateOnly? EndDate,
    string? RowVersion = null);
