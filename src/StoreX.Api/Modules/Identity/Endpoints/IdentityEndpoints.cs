using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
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
            if (request is null ||
                string.IsNullOrWhiteSpace(request.UserName) ||
                string.IsNullOrWhiteSpace(request.Password))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["userName"] = string.IsNullOrWhiteSpace(request?.UserName)
                        ? ["Username is required."]
                        : [],
                    ["password"] = string.IsNullOrWhiteSpace(request?.Password)
                        ? ["Password is required."]
                        : []
                });
            }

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
            if (request is null || string.IsNullOrWhiteSpace(request.RefreshToken))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["refreshToken"] = ["Refresh token is required."]
                });
            }

            var result = await authenticationService.RefreshAsync(request);

            if (result.IsFailure)
            {
                return Results.Unauthorized();
            }

            return Results.Ok(result.Value);
        })
.AllowAnonymous()
.RequireRateLimiting("refresh-revoke")
.WithName("RefreshToken");
        group.MapPost("/revoke", async (
            [FromBody] RevokeTokenRequest request,
            AuthenticationService authenticationService) =>
        {
            if (request is null || string.IsNullOrWhiteSpace(request.RefreshToken))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["refreshToken"] = ["Refresh token is required."]
                });
            }

            var result = await authenticationService.RevokeAsync(request);

            if (result.IsFailure)
            {
                return Results.Unauthorized();
            }

            return Results.NoContent();
        })
        .AllowAnonymous()
        .RequireRateLimiting("refresh-revoke")
        .WithName("RevokeToken");

        return app;
    }
}
