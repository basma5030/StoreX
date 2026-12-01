using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Domain;

public static class JournalEntryErrors
{
    public const string NotFoundCode = "Accounting.Journal.NotFound";
    public const string ValidationCode = "Accounting.Journal.Validation";
    public const string PeriodNotFoundCode = "Accounting.Journal.PeriodNotFound";
    public const string PeriodClosedCode = "Accounting.Journal.PeriodClosed";
    public const string AccountNotFoundCode = "Accounting.Journal.AccountNotFound";
    public const string AccountInactiveCode = "Accounting.Journal.AccountInactive";
    public const string AccountNotPostableCode = "Accounting.Journal.AccountNotPostable";
    public const string BranchNotFoundCode = "Accounting.Journal.BranchNotFound";
    public const string BranchInactiveCode = "Accounting.Journal.BranchInactive";
    public const string DuplicateSourceCode = "Accounting.Journal.DuplicateSource";
    public const string AlreadyReversedCode = "Accounting.Journal.AlreadyReversed";
    public const string CannotReverseReversalCode = "Accounting.Journal.CannotReverseReversal";

    public static readonly Error NotFound =
        new(NotFoundCode, "Journal entry was not found.");

    public static readonly Error DuplicateSource =
        new(DuplicateSourceCode,
            "A journal entry already exists for this source document.");

    public static readonly Error AlreadyReversed =
        new(AlreadyReversedCode, "The journal entry has already been reversed.");

    public static readonly Error CannotReverseReversal =
        new(CannotReverseReversalCode,
            "A reversal entry cannot be reversed.");

    public static Error Validation(string description) =>
        new(ValidationCode, description);

    public static Error PeriodNotFound(DateOnly date) =>
        new(PeriodNotFoundCode,
            $"No accounting period covers the date {date:yyyy-MM-dd}.");

    public static Error PeriodClosed(string periodName) =>
        new(PeriodClosedCode,
            $"The accounting period '{periodName}' is closed.");

    public static Error AccountNotFound(Guid accountId) =>
        new(AccountNotFoundCode, $"Account {accountId} was not found.");

    public static Error AccountInactive(string accountCode) =>
        new(AccountInactiveCode, $"Account '{accountCode}' is inactive.");

    public static Error AccountNotPostable(string accountCode) =>
        new(AccountNotPostableCode,
            $"Account '{accountCode}' is a group account and cannot be posted to.");

    public static Error BranchNotFound(Guid branchId) =>
        new(BranchNotFoundCode, $"Branch {branchId} was not found.");

    public static Error BranchInactive(string branchCode) =>
        new(BranchInactiveCode, $"Branch '{branchCode}' is inactive.");
}
