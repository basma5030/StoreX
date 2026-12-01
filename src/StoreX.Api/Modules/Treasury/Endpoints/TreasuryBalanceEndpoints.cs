using StoreX.Api.Modules.Treasury.Application;
using StoreX.Api.Modules.Treasury.Contracts;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Treasury.Endpoints;

public static class TreasuryBalanceEndpoints
{
    public static IEndpointRouteBuilder MapTreasuryBalanceEndpoints(
        this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/treasury/cashboxes/{id:guid}/balance", GetCashboxBalanceAsync)
            .WithTags("Treasury balances");

        app.MapGet("/api/treasury/bank-accounts/{id:guid}/balance", GetBankAccountBalanceAsync)
            .WithTags("Treasury balances");

        app.MapGet("/api/treasury/balances", GetAllAsync)
            .WithTags("Treasury balances");

        return app;
    }

    private static async Task<IResult> GetCashboxBalanceAsync(
        Guid id,
        ITreasuryBalanceQuery query,
        IClock clock,
        CancellationToken cancellationToken,
        DateOnly? asOfDate = null)
    {
        var result = await query.GetCashboxBalanceAsync(
            id, asOfDate ?? Today(clock), cancellationToken);

        return ToResult(result);
    }

    private static async Task<IResult> GetBankAccountBalanceAsync(
        Guid id,
        ITreasuryBalanceQuery query,
        IClock clock,
        CancellationToken cancellationToken,
        DateOnly? asOfDate = null)
    {
        var result = await query.GetBankAccountBalanceAsync(
            id, asOfDate ?? Today(clock), cancellationToken);

        return ToResult(result);
    }

    private static async Task<IResult> GetAllAsync(
        ITreasuryBalanceQuery query,
        IClock clock,
        CancellationToken cancellationToken,
        DateOnly? asOfDate = null,
        TreasuryAccountType? type = null,
        bool? isActive = null)
    {
        var results = await query.GetAllAsync(
            asOfDate ?? Today(clock), type, isActive, cancellationToken);

        return Results.Ok(results);
    }

    private static DateOnly Today(IClock clock) =>
        DateOnly.FromDateTime(clock.UtcNow);

    private static IResult ToResult(Result<TreasuryBalanceResponse> result)
    {
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : TreasuryProblem.From(result.Error);
    }
}
