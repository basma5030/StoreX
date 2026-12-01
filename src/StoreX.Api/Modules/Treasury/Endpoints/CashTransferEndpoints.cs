using StoreX.Api.Modules.Treasury.Application;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Endpoints;

public static class CashTransferEndpoints
{
    public static IEndpointRouteBuilder MapCashTransferEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/treasury/cash-transfers")
            .WithTags("Cash transfers");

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
        CreateCashTransferRequest request,
        ICashTransferService service,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateAsync(request, cancellationToken);

        if (result.IsFailure)
            return TreasuryProblem.From(result.Error);

        return Results.Created(
            $"/api/treasury/cash-transfers/{result.Value!.Id}",
            result.Value);
    }

    private static async Task<IResult> GetAllAsync(
        ICashTransferService service,
        CancellationToken cancellationToken,
        string? search = null,
        DocumentStatus? status = null,
        Guid? fromCashboxId = null,
        Guid? toCashboxId = null,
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
            fromCashboxId,
            toCashboxId,
            fromDate,
            toDate,
            cancellationToken);

        return Results.Ok(result);
    }

    private static async Task<IResult> GetByIdAsync(
        Guid id,
        ICashTransferService service,
        CancellationToken cancellationToken)
    {
        var result = await service.GetByIdAsync(id, cancellationToken);

        return ToResult(result);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateCashTransferRequest request,
        ICashTransferService service,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateAsync(id, request, cancellationToken);

        return ToResult(result);
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        ICashTransferService service,
        CancellationToken cancellationToken)
    {
        var result = await service.DeleteAsync(id, cancellationToken);

        return result.IsSuccess
            ? Results.NoContent()
            : TreasuryProblem.From(result.Error);
    }

    private static async Task<IResult> ConfirmAsync(
        Guid id,
        ICashTransferPostingService service,
        CancellationToken cancellationToken)
    {
        var result = await service.ConfirmAsync(id, cancellationToken);

        return ToResult(result);
    }

    private static async Task<IResult> ReverseAsync(
        Guid id,
        ReverseCashTransferRequest request,
        ICashTransferPostingService service,
        CancellationToken cancellationToken)
    {
        var result = await service.ReverseAsync(
            id, request.Reason, cancellationToken);

        return ToResult(result);
    }

    private static IResult ToResult(Result<CashTransferResponse> result)
    {
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : TreasuryProblem.From(result.Error);
    }
}
