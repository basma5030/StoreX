using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Domain;

public static class TreasuryErrors
{
    public const string ValidationCode = "Treasury.Validation";

    public const string CashboxNotFoundCode = "Treasury.Cashbox.NotFound";
    public const string CashboxDuplicateCodeCode = "Treasury.Cashbox.DuplicateCode";
    public const string BranchAlreadyHasCashboxCode = "Treasury.Cashbox.BranchAlreadyHasCashbox";

    public const string BankAccountNotFoundCode = "Treasury.BankAccount.NotFound";
    public const string BankAccountDuplicateCodeCode = "Treasury.BankAccount.DuplicateCode";

    public const string BranchNotFoundCode = "Treasury.Branch.NotFound";
    public const string BranchInactiveCode = "Treasury.Branch.Inactive";

    public const string AccountNotFoundCode = "Treasury.Account.NotFound";
    public const string AccountInactiveCode = "Treasury.Account.Inactive";
    public const string AccountNotPostableCode = "Treasury.Account.NotPostable";
    public const string AccountInUseCode = "Treasury.Account.InUse";

    public const string ReceiptNotFoundCode = "Treasury.Receipt.NotFound";
    public const string PaymentNotFoundCode = "Treasury.Payment.NotFound";
    public const string CashTransferNotFoundCode = "Treasury.CashTransfer.NotFound";

    public const string DocumentNotDraftCode = "Treasury.Document.NotDraft";
    public const string DocumentNotConfirmedCode = "Treasury.Document.NotConfirmed";
    public const string DocumentNumberConflictCode = "Treasury.Document.NumberConflict";
    public const string DocumentConcurrencyCode = "Treasury.Document.Concurrency";

    public const string PartyNotFoundCode = "Treasury.Party.NotFound";
    public const string PartyInactiveCode = "Treasury.Party.Inactive";
    public const string PartyArchivedCode = "Treasury.Party.Archived";

    public const string TreasuryAccountInactiveCode = "Treasury.TreasuryAccount.Inactive";
    public const string CashboxBranchMismatchCode = "Treasury.Cashbox.BranchMismatch";

    public const string SystemAccountMissingCode = "Treasury.SystemAccount.Missing";

    public static readonly Error CashboxNotFound =
        new(CashboxNotFoundCode, "Cashbox was not found.");

    public static readonly Error CashboxDuplicateCode =
        new(CashboxDuplicateCodeCode, "A cashbox with this code already exists.");

    public static readonly Error BranchAlreadyHasCashbox =
        new(BranchAlreadyHasCashboxCode, "This branch already has a cashbox.");

    public static readonly Error BankAccountNotFound =
        new(BankAccountNotFoundCode, "Bank account was not found.");

    public static readonly Error BankAccountDuplicateCode =
        new(BankAccountDuplicateCodeCode, "A bank account with this code already exists.");

    public static readonly Error BranchNotFound =
        new(BranchNotFoundCode, "Branch was not found.");

    public static readonly Error BranchInactive =
        new(BranchInactiveCode, "Branch is not active.");

    public static readonly Error AccountNotFound =
        new(AccountNotFoundCode, "Accounting account was not found.");

    public static readonly Error AccountInactive =
        new(AccountInactiveCode, "Accounting account is not active.");

    public static readonly Error AccountNotPostable =
        new(AccountNotPostableCode, "Accounting account cannot be posted to.");

    public static readonly Error AccountInUse =
        new(AccountInUseCode,
            "This accounting account is already used by another cashbox or bank account.");

    public static readonly Error ReceiptNotFound =
        new(ReceiptNotFoundCode, "Receipt was not found.");

    public static readonly Error PaymentNotFound =
        new(PaymentNotFoundCode, "Payment was not found.");

    public static readonly Error CashTransferNotFound =
        new(CashTransferNotFoundCode, "Cash transfer was not found.");

    public static readonly Error DocumentNotDraft =
        new(DocumentNotDraftCode, "Only a draft document can be changed, deleted or confirmed.");

    public static readonly Error DocumentNotConfirmed =
        new(DocumentNotConfirmedCode, "Only a confirmed document can be reversed.");

    public static readonly Error DocumentNumberConflict =
        new(DocumentNumberConflictCode,
            "Could not generate a unique document number. Please try again.");

    public static readonly Error DocumentConcurrency =
        new(DocumentConcurrencyCode,
            "The document was changed by someone else. Reload it and try again.");

    public static readonly Error PartyNotFound =
        new(PartyNotFoundCode, "Customer or supplier was not found.");

    public static readonly Error PartyInactive =
        new(PartyInactiveCode, "Customer or supplier is not active.");

    public static readonly Error PartyArchived =
        new(PartyArchivedCode, "Customer or supplier is archived.");

    public static readonly Error TreasuryAccountInactive =
        new(TreasuryAccountInactiveCode, "The cashbox or bank account is not active.");

    public static readonly Error CashboxBranchMismatch =
        new(CashboxBranchMismatchCode,
            "The cashbox belongs to a different branch than the document.");

    public static readonly Error SystemAccountMissing =
        new(SystemAccountMissingCode,
            "A required system account (Receivables or Payables) is not set up in the chart of accounts.");

    public static Error Validation(string description) =>
        new(ValidationCode, description);
}
