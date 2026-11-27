namespace StoreX.Api.Modules.Identity.Application;

public sealed record UserResponse(
    Guid Id,
    string UserName,
    string DisplayName,
    string Email,
    Guid? BranchId,
    bool IsActive,
    DateTime CreatedAtUtc);
