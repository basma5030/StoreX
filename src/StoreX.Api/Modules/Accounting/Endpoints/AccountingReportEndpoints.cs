using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Endpoints;

public static class AccountingReportEndpoints
{
    public static IEndpointRouteBuilder MapAccountingReportEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/accounting/reports")
            .WithTags("Accounting Reports");

        group.MapGet("/trial-balance", GetTrialBalanceAsync);
        group.MapGet(
            "/accounts/{accountId:guid}/statement",
            GetAccountStatementAsync);
        group.MapGet(
            "/parties/{partyType}/{partyId:guid}/statement",
            GetPartyStatementAsync);
        group.MapGet(
            "/parties/{partyType}/{partyId:guid}/balance",
            GetPartyBalanceAsync);

        return app;
    }

    private static async Task<IResult> GetTrialBalanceAsync(
        DateOnly? fromDate,
        DateOnly? toDate,
        IAccountingReportService service,
        CancellationToken cancellationToken)
    {
        var rangeError = ValidateRange(fromDate, toDate);

        if (rangeError is not null)
            return ToProblem(rangeError);

        var result = await service.GetTrialBalanceAsync(
            fromDate!.Value, toDate!.Value, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> GetAccountStatementAsync(
        Guid accountId,
        DateOnly? fromDate,
        DateOnly? toDate,
        IAccountingReportService service,
        CancellationToken cancellationToken)
    {
        var rangeError = ValidateRange(fromDate, toDate);

        if (rangeError is not null)
            return ToProblem(rangeError);

        var result = await service.GetAccountStatementAsync(
            accountId, fromDate!.Value, toDate!.Value, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> GetPartyStatementAsync(
        string partyType,
        Guid partyId,
        DateOnly? fromDate,
        DateOnly? toDate,
        IPartyLedgerQuery query,
        CancellationToken cancellationToken)
    {
        var partyError = ValidateParty(partyType, partyId, out var type);

        if (partyError is not null)
            return ToProblem(partyError);

        var rangeError = ValidateRange(fromDate, toDate);

        if (rangeError is not null)
            return ToProblem(rangeError);

        var statement = await query.GetStatementAsync(
            type, partyId, fromDate!.Value, toDate!.Value, cancellationToken);

        return Results.Ok(statement);
    }

    private static async Task<IResult> GetPartyBalanceAsync(
        string partyType,
        Guid partyId,
        DateOnly? asOfDate,
        IPartyLedgerQuery query,
        CancellationToken cancellationToken)
    {
        var partyError = ValidateParty(partyType, partyId, out var type);

        if (partyError is not null)
            return ToProblem(partyError);

        if (asOfDate is null)
            return ToProblem(ReportErrors.Validation(
                "asOfDate is required (yyyy-MM-dd)."));

        var balance = await query.GetBalanceAsync(
            type, partyId, asOfDate.Value, cancellationToken);

        return Results.Ok(balance);
    }

    private static Error? ValidateRange(DateOnly? fromDate, DateOnly? toDate)
    {
        if (fromDate is null || toDate is null)
            return ReportErrors.Validation(
                "Both fromDate and toDate are required (yyyy-MM-dd).");

        if (fromDate > toDate)
            return ReportErrors.Validation(
                "The start date must be on or before the end date.");

        return null;
    }

    private static Error? ValidateParty(
        string partyType,
        Guid partyId,
        out PartyType type)
    {
        if (!Enum.TryParse(partyType, ignoreCase: true, out type) ||
            !Enum.IsDefined(type))
        {
            return ReportErrors.Validation(
                "Party type must be Customer or Supplier.");
        }

        if (partyId == Guid.Empty)
            return ReportErrors.Validation("Party id cannot be empty.");

        return null;
    }

    private static IResult ToProblem(Error error)
    {
        var statusCode = error.Code switch
        {
            AccountErrors.NotFoundCode => StatusCodes.Status404NotFound,
            ReportErrors.ValidationCode => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status400BadRequest
        };

        return Results.Problem(
            statusCode: statusCode,
            title: "Accounting report failed.",
            detail: error.Description,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = error.Code
            });
    }
}
