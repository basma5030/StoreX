namespace StoreX.Api.Modules.Identity.Application;

public sealed record UpdateUserRequest(
    string DisplayName,
    string Email,
    Guid? BranchId);
