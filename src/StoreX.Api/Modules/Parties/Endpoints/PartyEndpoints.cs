using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Parties.Application;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Parties.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Parties.Endpoints;

public static class PartyEndpoints
{
    public static IEndpointRouteBuilder MapPartyEndpoints(
        this IEndpointRouteBuilder app)
    {
        MapPartyGroup(app, "/api/parties/customers", "Customers", PartyType.Customer);
        MapPartyGroup(app, "/api/parties/suppliers", "Suppliers", PartyType.Supplier);

        return app;
    }

    private static void MapPartyGroup(
        IEndpointRouteBuilder app,
        string route,
        string tag,
        PartyType partyType)
    {
        var group = app.MapGroup(route).WithTags(tag);

        group.MapPost("", async Task<IResult> (
            CreatePartyRequest request,
            IPartyService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CreateAsync(
                partyType, request, cancellationToken);

            if (result.IsFailure)
                return ToProblem(result.Error);

            return Results.Created(
                $"{route}/{result.Value!.Id}",
                result.Value);
        });

        group.MapGet("", async Task<IResult> (
            IPartyService service,
            CancellationToken cancellationToken,
            string? search = null,
            bool? isActive = null,
            bool includeArchived = false,
            int pageNumber = 1,
            int pageSize = 20) =>
        {
            var request = new PagedRequest
            {
                PageNumber = pageNumber,
                PageSize = pageSize
            };

            var result = await service.GetAllAsync(
                partyType,
                request,
                search,
                isActive,
                includeArchived,
                cancellationToken);

            return Results.Ok(result);
        });

        group.MapGet("/{id:guid}", async Task<IResult> (
            Guid id,
            IPartyService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.GetByIdAsync(
                partyType, id, cancellationToken);

            return ToResult(result);
        });

        group.MapPut("/{id:guid}", async Task<IResult> (
            Guid id,
            UpdatePartyRequest request,
            IPartyService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.UpdateAsync(
                partyType, id, request, cancellationToken);

            return ToResult(result);
        });

        group.MapPatch("/{id:guid}/status", async Task<IResult> (
            Guid id,
            ChangePartyStatusRequest request,
            IPartyService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ChangeStatusAsync(
                partyType, id, request.IsActive, cancellationToken);

            return ToResult(result);
        });

        group.MapPost("/{id:guid}/archive", async Task<IResult> (
            Guid id,
            IPartyService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ArchiveAsync(
                partyType, id, cancellationToken);

            return ToResult(result);
        });

        group.MapPost("/{id:guid}/restore", async Task<IResult> (
            Guid id,
            IPartyService service,
            CancellationToken cancellationToken) =>
        {
            var result = await service.RestoreAsync(
                partyType, id, cancellationToken);

            return ToResult(result);
        });
    }

    private static IResult ToResult(Result<PartyResponse> result)
    {
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : ToProblem(result.Error);
    }

    private static IResult ToProblem(Error error)
    {
        var statusCode = error.Code switch
        {
            PartyErrors.NotFoundCode => StatusCodes.Status404NotFound,
            PartyErrors.DuplicateCodeCode => StatusCodes.Status409Conflict,
            PartyErrors.ArchivedCode => StatusCodes.Status409Conflict,
            PartyErrors.AlreadyArchivedCode => StatusCodes.Status409Conflict,
            PartyErrors.NotArchivedCode => StatusCodes.Status409Conflict,
            PartyErrors.ValidationCode => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status400BadRequest
        };

        return Results.Problem(
            statusCode: statusCode,
            title: "Party operation failed.",
            detail: error.Description,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = error.Code
            });
    }
}
