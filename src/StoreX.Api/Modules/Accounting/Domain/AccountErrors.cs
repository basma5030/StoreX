using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Domain;

public static class AccountErrors
{
    public const string NotFoundCode = "Accounting.Account.NotFound";
    public const string DuplicateCodeCode = "Accounting.Account.DuplicateCode";
    public const string DuplicateSystemKeyCode = "Accounting.Account.DuplicateSystemKey";
    public const string ValidationCode = "Accounting.Account.Validation";
    public const string InvalidParentCode = "Accounting.Account.InvalidParent";
    public const string ConcurrencyCode = "Accounting.Account.Concurrency";

    public static readonly Error NotFound =
        new(NotFoundCode, "Account was not found.");

    public static readonly Error DuplicateCode =
        new(DuplicateCodeCode, "An account with this code already exists.");

    public static readonly Error DuplicateSystemKey =
        new(DuplicateSystemKeyCode, "An account with this system key already exists.");

    public static readonly Error Concurrency =
        new(ConcurrencyCode,
            "The account was changed by someone else. Reload it and try again.");

    public static Error Validation(string description) =>
        new(ValidationCode, description);

    public static Error InvalidParent(string description) =>
        new(InvalidParentCode, description);
}
