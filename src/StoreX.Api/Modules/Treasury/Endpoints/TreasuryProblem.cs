using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Endpoints;

internal static class TreasuryProblem
{
    public static IResult From(Error error)
    {
        var statusCode = error.Code switch
        {
            TreasuryErrors.CashboxNotFoundCode => StatusCodes.Status404NotFound,
            TreasuryErrors.BankAccountNotFoundCode => StatusCodes.Status404NotFound,
            TreasuryErrors.ReceiptNotFoundCode => StatusCodes.Status404NotFound,
            TreasuryErrors.PaymentNotFoundCode => StatusCodes.Status404NotFound,
            TreasuryErrors.CashTransferNotFoundCode => StatusCodes.Status404NotFound,

            TreasuryErrors.CashboxDuplicateCodeCode => StatusCodes.Status409Conflict,
            TreasuryErrors.BankAccountDuplicateCodeCode => StatusCodes.Status409Conflict,
            TreasuryErrors.BranchAlreadyHasCashboxCode => StatusCodes.Status409Conflict,
            TreasuryErrors.AccountInUseCode => StatusCodes.Status409Conflict,
            TreasuryErrors.DocumentNotDraftCode => StatusCodes.Status409Conflict,
            TreasuryErrors.DocumentNotConfirmedCode => StatusCodes.Status409Conflict,
            TreasuryErrors.DocumentNumberConflictCode => StatusCodes.Status409Conflict,
            TreasuryErrors.DocumentConcurrencyCode => StatusCodes.Status409Conflict,

            _ => StatusCodes.Status400BadRequest
        };

        return Results.Problem(
            statusCode: statusCode,
            title: "Treasury operation failed.",
            detail: error.Description,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = error.Code
            });
    }
}
