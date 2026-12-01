using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Parties.Application;
using StoreX.Api.Modules.Parties.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Parties.Endpoints;

/// <summary>
/// Party balances and statements. The numbers come from Accounting through
/// IPartyLedgerQuery; Parties only checks that the party exists.
/// </summary>
public static class PartyLedgerEndpoints
{
    public static IEndpointRouteBuilder MapPartyLedgerEndpoints(
        this IEndpointRouteBuilder app)
    {
        MapLedgerGroup(app, "/api/parties/customers", "Customers", PartyType.Customer);
        MapLedgerGroup(app, "/api/parties/suppliers", "Suppliers", PartyType.Supplier);

        return app;
    }

    private static void MapLedgerGroup(
        IEndpointRouteBuilder app,
        string route,
        string tag,
        PartyType partyType)
    {
        var group = app.MapGroup(route).WithTags(tag);

        group.MapGet("/{id:guid}/balance", async Task<IResult> (
            Guid id,
            DateOnly? asOfDate,
            IPartyService parties,
            IPartyLedgerQuery ledger,
            CancellationToken cancellationToken) =>
        {
            if (asOfDate is null)
                return ToProblem(PartyErrors.Validation(
                    "asOfDate is required (yyyy-MM-dd)."));

            var party = await parties.GetByIdAsync(
                partyType, id, cancellationToken);

            if (party.IsFailure)
                return ToProblem(party.Error);

            var balance = await ledger.GetBalanceAsync(
                partyType, id, asOfDate.Value, cancellationToken);

            return Results.Ok(balance);
        });

        group.MapGet("/{id:guid}/statement", async Task<IResult> (
            Guid id,
            DateOnly? fromDate,
            DateOnly? toDate,
            IPartyService parties,
            IPartyLedgerQuery ledger,
            CancellationToken cancellationToken) =>
        {
            if (fromDate is null || toDate is null)
                return ToProblem(PartyErrors.Validation(
                    "Both fromDate and toDate are required (yyyy-MM-dd)."));

            if (fromDate > toDate)
                return ToProblem(PartyErrors.Validation(
                    "The start date must be on or before the end date."));

            var party = await parties.GetByIdAsync(
                partyType, id, cancellationToken);

            if (party.IsFailure)
                return ToProblem(party.Error);

            var statement = await ledger.GetStatementAsync(
                partyType, id, fromDate.Value, toDate.Value, cancellationToken);

            return Results.Ok(statement);
        });
    }

    private static IResult ToProblem(Error error)
    {
        var statusCode = error.Code switch
        {
            PartyErrors.NotFoundCode => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status400BadRequest
        };

        return Results.Problem(
            statusCode: statusCode,
            title: "Party ledger request failed.",
            detail: error.Description,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = error.Code
            });
    }
}
