namespace StoreX.Api.Modules.Accounting.Contracts;

/// <summary>
/// Type is one of: Asset, Liability, Equity, Revenue, Expense.
/// SystemKey is optional and must be one of SystemAccountKeys.
/// </summary>
public sealed record CreateAccountRequest(
    string? Code,
    string? Name,
    string? Type,
    bool IsPostable,
    Guid? ParentId,
    string? SystemKey);
