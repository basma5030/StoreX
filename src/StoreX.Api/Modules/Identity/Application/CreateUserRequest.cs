namespace StoreX.Api.Modules.Identity.Application;

public sealed record CreateUserRequest(
    string UserName,
    string DisplayName,
    string Email,
    string Password,
    Guid? BranchId);
