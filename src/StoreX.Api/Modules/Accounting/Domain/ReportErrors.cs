using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Domain;

public static class ReportErrors
{
    public const string ValidationCode = "Accounting.Report.Validation";

    public static Error Validation(string description) =>
        new(ValidationCode, description);
}
