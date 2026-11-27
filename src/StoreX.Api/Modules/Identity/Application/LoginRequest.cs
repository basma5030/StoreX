namespace StoreX.Api.Modules.Identity.Application;

public sealed record LoginRequest(
    string UserName,
    string Password);
