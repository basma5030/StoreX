using StoreX.Api.Modules.Treasury.Application;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Endpoints;

public static class CashboxEndpoints
{
    public static IEndpointRouteBuilder MapCashboxEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/treasury/cashboxes")
            .WithTags("Cashboxes");

        group.MapPost("", CreateAsync);
        group.MapGet("", GetAllAsync);
        group.MapGet("/{id:guid}", GetByIdAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapPatch("/{id:guid}/status", ChangeStatusAsync);

        return app;
    }

    private static async Task<IResult> CreateAsync(
        CreateCashboxRequest request,
        ICashboxService service,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateAsync(request, cancellationToken);

        if (result.IsFailure)
            return TreasuryProblem.From(result.Error);

        return Results.Created(
            $"/api/treasury/cashboxes/{result.Value!.Id}",
            result.Value);
    }

    private static async Task<IResult> GetAllAsync(
        ICashboxService service,
        CancellationToken cancellationToken,
        string? search = null,
        bool? isActive = null,
        int pageNumber = 1,
        int pageSize = 20)
    {
        var request = new PagedRequest
        {
            PageNumber = pageNumber,
            PageSize = pageSize
        };

        var result = await service.GetAllAsync(
            request, search, isActive, cancellationToken);

        return Results.Ok(result);
    }

    private static async Task<IResult> GetByIdAsync(
        Guid id,
        ICashboxService service,
        CancellationToken cancellationToken)
    {
        var result = await service.GetByIdAsync(id, cancellationToken);

        return ToResult(result);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateCashboxRequest request,
        ICashboxService service,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateAsync(id, request, cancellationToken);

        return ToResult(result);
    }

    private static async Task<IResult> ChangeStatusAsync(
        Guid id,
        ChangeTreasuryStatusRequest request,
        ICashboxService service,
        CancellationToken cancellationToken)
    {
        var result = await service.ChangeStatusAsync(
            id, request.IsActive, cancellationToken);

        return ToResult(result);
    }

    private static IResult ToResult(Result<CashboxResponse> result)
    {
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : TreasuryProblem.From(result.Error);
    }
}
