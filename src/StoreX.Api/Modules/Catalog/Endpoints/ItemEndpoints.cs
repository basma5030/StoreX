using StoreX.Api.Modules.Catalog.Application;
using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Modules.Catalog.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Endpoints;

public static class ItemEndpoints
{
    public static IEndpointRouteBuilder MapItemEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/items")
            .WithTags("Items")
            .RequireAuthorization();

        group.MapPost("", CreateAsync)
            .RequireAuthorization(PermissionPolicy.HasPermission(CatalogPermissions.ItemsCreate));
        group.MapGet("", GetAllAsync)
            .RequireAuthorization(PermissionPolicy.HasPermission(CatalogPermissions.ItemsRead));
        group.MapGet("/{id:guid}", GetByIdAsync)
            .RequireAuthorization(PermissionPolicy.HasPermission(CatalogPermissions.ItemsRead));
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(PermissionPolicy.HasPermission(CatalogPermissions.ItemsUpdate));
        group.MapPatch("/{id:guid}/status", ChangeStatusAsync)
            .RequireAuthorization(PermissionPolicy.HasPermission(CatalogPermissions.ItemsUpdate));
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(PermissionPolicy.HasPermission(CatalogPermissions.ItemsArchive));

        return app;
    }

    private static async Task<IResult> CreateAsync(
        CreateItemRequest request,
        IItemService service,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateAsync(request, cancellationToken);

        if (result.IsFailure)
            return ToProblem(result.Error);

        return Results.Created(
            $"/api/items/{result.Value!.Id}",
            result.Value);
    }

    private static async Task<IResult> GetAllAsync(
        IItemService service,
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
        IItemService service,
        CancellationToken cancellationToken)
    {
        var result = await service.GetByIdAsync(id, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateItemRequest request,
        IItemService service,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> ChangeStatusAsync(
        Guid id,
        bool isActive,
        IItemService service,
        CancellationToken cancellationToken)
    {
        var result = await service.ChangeStatusAsync(
            id, isActive, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        IItemService service,
        CancellationToken cancellationToken)
    {
        var result = await service.DeleteAsync(id, cancellationToken);

        return result.IsSuccess
            ? Results.NoContent()
            : ToProblem(result.Error);
    }

    private static IResult ToProblem(Error error)
    {
        var statusCode = error.Code switch
        {
            ItemErrors.NotFoundCode => StatusCodes.Status404NotFound,
            ItemErrors.DuplicateCodeCode => StatusCodes.Status409Conflict,
            ItemErrors.HasHistoryCode => StatusCodes.Status409Conflict,
            ItemErrors.ValidationCode => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status400BadRequest
        };

        return Results.Problem(
            statusCode: statusCode,
            title: "Item operation failed.",
            detail: error.Description,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = error.Code
            });
    }
}
