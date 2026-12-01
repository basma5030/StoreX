namespace StoreX.Api.Modules.Accounting.Contracts;

public sealed record ChangeAccountStatusRequest(
    bool IsActive,
    string? RowVersion = null);
