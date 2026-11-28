namespace StoreX.Api.Modules.Identity.Application;

public sealed record RevokeTokenRequest(
    string RefreshToken);
