using StoreX.Api.Modules.Treasury.Application;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Endpoints;

public static class ReceiptEndpoints
{
    public static IEndpointRouteBuilder MapReceiptEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/treasury/receipts")
            .WithTags("Receipts");

        group.MapPost("", CreateAsync);
        group.MapGet("", GetAllAsync);
        group.MapGet("/{id:guid}", GetByIdAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapDelete("/{id:guid}", DeleteAsync);
        group.MapPost("/{id:guid}/confirm", ConfirmAsync);
        group.MapPost("/{id:guid}/reverse", ReverseAsync);

        return app;
    }

    private static async Task<IResult> CreateAsync(
        CreateReceiptRequest request,
        IReceiptService service,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateAsync(request, cancellationToken);

        if (result.IsFailure)
            return TreasuryProblem.From(result.Error);

        return Results.Created(
            $"/api/treasury/receipts/{result.Value!.Id}",
            result.Value);
    }

    private static async Task<IResult> GetAllAsync(
        IReceiptService service,
        CancellationToken cancellationToken,
        string? search = null,
        DocumentStatus? status = null,
        Guid? branchId = null,
        Guid? customerId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int pageNumber = 1,
        int pageSize = 20)
    {
        var request = new PagedRequest
        {
            PageNumber = pageNumber,
            PageSize = pageSize
        };

        var result = await service.GetAllAsync(
            request,
            search,
            status,
            branchId,
            customerId,
            fromDate,
            toDate,
            cancellationToken);

        return Results.Ok(result);
    }

    private static async Task<IResult> GetByIdAsync(
        Guid id,
        IReceiptService service,
        CancellationToken cancellationToken)
    {
        var result = await service.GetByIdAsync(id, cancellationToken);

        return ToResult(result);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateReceiptRequest request,
        IReceiptService service,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateAsync(id, request, cancellationToken);

        return ToResult(result);
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        IReceiptService service,
        CancellationToken cancellationToken)
    {
        var result = await service.DeleteAsync(id, cancellationToken);

        return result.IsSuccess
            ? Results.NoContent()
            : TreasuryProblem.From(result.Error);
    }

    private static async Task<IResult> ConfirmAsync(
        Guid id,
        IReceiptPostingService service,
        CancellationToken cancellationToken)
    {
        var result = await service.ConfirmAsync(id, cancellationToken);

        return ToResult(result);
    }

    private static async Task<IResult> ReverseAsync(
        Guid id,
        ReverseReceiptRequest request,
        IReceiptPostingService service,
        CancellationToken cancellationToken)
    {
        var result = await service.ReverseAsync(
            id, request.Reason, cancellationToken);

        return ToResult(result);
    }

    private static IResult ToResult(Result<ReceiptResponse> result)
    {
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : TreasuryProblem.From(result.Error);
    }
}
