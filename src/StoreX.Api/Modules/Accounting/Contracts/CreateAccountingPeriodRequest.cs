namespace StoreX.Api.Modules.Accounting.Contracts;

public sealed record CreateAccountingPeriodRequest(
    string? Name,
    DateOnly? StartDate,
    DateOnly? EndDate);
