using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Domain;

public static class AccountingPeriodErrors
{
    public const string NotFoundCode = "Accounting.Period.NotFound";
    public const string OverlapCode = "Accounting.Period.Overlap";
    public const string AlreadyClosedCode = "Accounting.Period.AlreadyClosed";
    public const string AlreadyOpenCode = "Accounting.Period.AlreadyOpen";
    public const string ValidationCode = "Accounting.Period.Validation";
    public const string ConcurrencyCode = "Accounting.Period.Concurrency";

    public static readonly Error NotFound =
        new(NotFoundCode, "Accounting period was not found.");

    public static readonly Error Overlap =
        new(OverlapCode, "The period overlaps with an existing accounting period.");

    public static readonly Error AlreadyClosed =
        new(AlreadyClosedCode, "The accounting period is closed.");

    public static readonly Error AlreadyOpen =
        new(AlreadyOpenCode, "The accounting period is already open.");

    public static readonly Error Concurrency =
        new(ConcurrencyCode,
            "The accounting period was changed by someone else. Reload it and try again.");

    public static Error Validation(string description) =>
        new(ValidationCode, description);
}
