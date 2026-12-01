namespace StoreX.Api.Modules.Accounting.Contracts;

/// <summary>
/// A party balance up to a date.
/// Balance = TotalDebit - TotalCredit. A positive balance means the party
/// owes the company (typical for a customer). A negative balance means the
/// company owes the party (typical for a supplier).
/// </summary>
public sealed record PartyBalanceResponse(
    PartyType PartyType,
    Guid PartyId,
    DateOnly AsOfDate,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal Balance);
