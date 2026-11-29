using StoreX.Api.Modules.Catalog.Application;
using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Modules.Catalog.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Endpoints;

public static class UnitEndpoints
{
    public static IEndpointRouteBuilder MapUnitEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/units")
            .WithTags("Units")
            .RequireAuthorization();

        group.MapPost("", CreateAsync)
            .RequireAuthorization(PermissionPolicy.HasPermission(CatalogPermissions.UnitsCreate));
        group.MapGet("", GetAllAsync)
            .RequireAuthorization(PermissionPolicy.HasPermission(CatalogPermissions.UnitsRead));
        group.MapGet("/{id:guid}", GetByIdAsync)
            .RequireAuthorization(PermissionPolicy.HasPermission(CatalogPermissions.UnitsRead));
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(PermissionPolicy.HasPermission(CatalogPermissions.UnitsUpdate));
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(PermissionPolicy.HasPermission(CatalogPermissions.UnitsArchive));

        return app;
    }

    private static async Task<IResult> CreateAsync(
        CreateUnitRequest request,
        IUnitService service,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateAsync(request, cancellationToken);

        if (result.IsFailure)
            return ToProblem(result.Error);

        return Results.Created(
            $"/api/units/{result.Value!.Id}",
            result.Value);
    }

    private static async Task<IResult> GetAllAsync(
        IUnitService service,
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
        IUnitService service,
        CancellationToken cancellationToken)
    {
        var result = await service.GetByIdAsync(id, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateUnitRequest request,
        IUnitService service,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        IUnitService service,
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
            UnitErrors.NotFoundCode => StatusCodes.Status404NotFound,
            UnitErrors.DuplicateCodeCode => StatusCodes.Status409Conflict,
            UnitErrors.InUseCode => StatusCodes.Status409Conflict,
            UnitErrors.ValidationCode => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status400BadRequest
        };

        return Results.Problem(
            statusCode: statusCode,
            title: "Unit operation failed.",
            detail: error.Description,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = error.Code
            });
    }
}
