using StoreX.Api.Modules.Catalog.Application;
using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Endpoints;

public static class PriceProposalEndpoints
{
    public static IEndpointRouteBuilder MapPriceProposalEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/price-proposals")
            .WithTags("Price Proposals");

        group.MapPost("", CreateAsync);
        group.MapGet("", GetAllAsync);
        group.MapGet("/{id:guid}", GetByIdAsync);
        group.MapPost("/{id:guid}/approve", ApproveAsync);
        group.MapPost("/{id:guid}/reject", RejectAsync);

        return app;
    }

    private static async Task<IResult> CreateAsync(
        CreatePriceProposalRequest request,
        IPriceProposalService service,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateAsync(request, cancellationToken);

        if (result.IsFailure)
            return ToProblem(result.Error);

        return Results.Created(
            $"/api/price-proposals/{result.Value!.Id}",
            result.Value);
    }

    private static async Task<IResult> GetAllAsync(
        IPriceProposalService service,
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
        IPriceProposalService service,
        CancellationToken cancellationToken)
    {
        var result = await service.GetByIdAsync(id, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> ApproveAsync(
        Guid id,
        IPriceProposalService service,
        CancellationToken cancellationToken)
    {
        var result = await service.ApproveAsync(id, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> RejectAsync(
        Guid id,
        IPriceProposalService service,
        CancellationToken cancellationToken)
    {
        var result = await service.RejectAsync(id, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static IResult ToProblem(Error error)
    {
        var statusCode = error.Code switch
        {
            "Catalog.PriceProposal.NotFound" => StatusCodes.Status404NotFound,
            "Catalog.PriceProposal.Validation" => StatusCodes.Status400BadRequest,
            "Catalog.PriceProposal.Concurrency" => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };

        return Results.Problem(
            statusCode: statusCode,
            title: "Price Proposal operation failed.",
            detail: error.Description,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = error.Code
            });
    }
}
