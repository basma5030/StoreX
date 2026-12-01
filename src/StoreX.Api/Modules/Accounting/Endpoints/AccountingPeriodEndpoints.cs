using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Accounting.Endpoints;

public static class AccountingPeriodEndpoints
{
    public static IEndpointRouteBuilder MapAccountingPeriodEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/accounting-periods")
            .WithTags("Accounting Periods");

        group.MapPost("", CreateAsync);
        group.MapGet("", GetAllAsync);
        group.MapGet("/{id:guid}", GetByIdAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapPost("/{id:guid}/close", CloseAsync);
        group.MapPost("/{id:guid}/reopen", ReopenAsync);

        return app;
    }

    private static async Task<IResult> CreateAsync(
        CreateAccountingPeriodRequest request,
        IAccountingPeriodService service,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateAsync(request, cancellationToken);

        if (result.IsFailure)
            return ToProblem(result.Error);

        return Results.Created(
            $"/api/accounting-periods/{result.Value!.Id}",
            result.Value);
    }

    private static async Task<IResult> GetAllAsync(
        IAccountingPeriodService service,
        CancellationToken cancellationToken,
        int pageNumber = 1,
        int pageSize = 20)
    {
        var request = new PagedRequest
        {
            PageNumber = pageNumber,
            PageSize = pageSize
        };

        var result = await service.GetAllAsync(request, cancellationToken);

        return Results.Ok(result);
    }

    private static async Task<IResult> GetByIdAsync(
        Guid id,
        IAccountingPeriodService service,
        CancellationToken cancellationToken)
    {
        var result = await service.GetByIdAsync(id, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateAccountingPeriodRequest request,
        IAccountingPeriodService service,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> CloseAsync(
        Guid id,
        IAccountingPeriodService service,
        CancellationToken cancellationToken)
    {
        var result = await service.CloseAsync(id, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> ReopenAsync(
        Guid id,
        IAccountingPeriodService service,
        CancellationToken cancellationToken)
    {
        var result = await service.ReopenAsync(id, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static IResult ToProblem(Error error)
    {
        var statusCode = error.Code switch
        {
            AccountingPeriodErrors.NotFoundCode => StatusCodes.Status404NotFound,
            AccountingPeriodErrors.OverlapCode => StatusCodes.Status409Conflict,
            AccountingPeriodErrors.AlreadyClosedCode => StatusCodes.Status409Conflict,
            AccountingPeriodErrors.AlreadyOpenCode => StatusCodes.Status409Conflict,
            AccountingPeriodErrors.ConcurrencyCode => StatusCodes.Status409Conflict,
            AccountingPeriodErrors.ValidationCode => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status400BadRequest
        };

        return Results.Problem(
            statusCode: statusCode,
            title: "Accounting period operation failed.",
            detail: error.Description,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = error.Code
            });
    }
}
