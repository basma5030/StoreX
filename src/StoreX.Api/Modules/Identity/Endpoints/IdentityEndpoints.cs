using Microsoft.AspNetCore.Mvc;
using StoreX.Api.Modules.Identity.Application;

namespace StoreX.Api.Modules.Identity.Endpoints;

public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/identity")
            .WithTags("Identity");

        group.MapPost("/login", async (
            [FromBody] LoginRequest request,
            AuthenticationService authenticationService) =>
        {
            var result = await authenticationService.LoginAsync(request);

            if (result.IsFailure)
            {
                return Results.Unauthorized();
            }

            return Results.Ok(result.Value);
        })
        .AllowAnonymous()
        .RequireRateLimiting("login")
        .WithName("Login");
        group.MapPost("/refresh", async (
    [FromBody] RefreshTokenRequest request,
    AuthenticationService authenticationService) =>
        {
            var result = await authenticationService.RefreshAsync(request);

            if (result.IsFailure)
            {
                return Results.Unauthorized();
            }

            return Results.Ok(result.Value);
        })
.AllowAnonymous()
.WithName("RefreshToken");
        group.MapPost("/revoke", async (
            [FromBody] RevokeTokenRequest request,
            AuthenticationService authenticationService) =>
        {
            var result = await authenticationService.RevokeAsync(request);

            if (result.IsFailure)
            {
                return Results.Unauthorized();
            }

            return Results.NoContent();
        })
        .AllowAnonymous()
        .WithName("RevokeToken");

        return app;
    }
}
