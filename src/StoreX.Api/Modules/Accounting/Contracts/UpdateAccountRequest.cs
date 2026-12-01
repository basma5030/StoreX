namespace StoreX.Api.Modules.Accounting.Contracts;

public sealed record UpdateAccountRequest(
    string? Name,
    bool IsPostable,
    string? RowVersion = null);
