using Microsoft.AspNetCore.Identity;
using System.Net.Mail;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Shared;
using StoreX.Api.Modules.Organization.Contracts;

namespace StoreX.Api.Modules.Identity.Application;

public sealed class UserManagementService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IIdentityUserQuery _userQuery;
    private readonly IRefreshTokenStore _refreshTokenStore;
    private readonly IIdentityTransaction _identityTransaction;
    private readonly IIdentityPermissionStore _permissionStore;
    private readonly IBranchLookup _branchLookup;

    public UserManagementService(
     UserManager<ApplicationUser> userManager,
     RoleManager<ApplicationRole> roleManager,
     IClock clock,
     ICurrentUser currentUser,
     IIdentityUserQuery userQuery,
     IRefreshTokenStore refreshTokenStore,
     IIdentityTransaction identityTransaction,
     IIdentityPermissionStore permissionStore,
     IBranchLookup branchLookup)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _clock = clock;
        _currentUser = currentUser;
        _userQuery = userQuery;
        _refreshTokenStore = refreshTokenStore;
        _identityTransaction = identityTransaction;
        _permissionStore = permissionStore;
        _branchLookup = branchLookup;
    }
    public async Task<Result<UserResponse>> CreateUserAsync(
    CreateUserRequest request)
    {
        if (request is null)
        {
            return Result<UserResponse>.Failure(
                new Error("Identity.InvalidUserRequest", "A user request is required."));
        }

        var userName = request.UserName?.Trim();
        var email = request.Email?.Trim();
        var password = request.Password;
        if (string.IsNullOrWhiteSpace(userName) || userName.Length > 256 ||
            string.IsNullOrWhiteSpace(email) || email.Length > 256 ||
            !MailAddress.TryCreate(email, out var parsedEmail) ||
            !string.Equals(parsedEmail.Address, email, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(password))
        {
            return Result<UserResponse>.Failure(
                new Error("Identity.InvalidUserDetails",
                    "A valid username, email address, and password are required."));
        }

        var displayName = request.DisplayName?.Trim();
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 150)
        {
            return Result<UserResponse>.Failure(
                new Error(
                    "Identity.InvalidDisplayName",
                    "Display name is required and must not exceed 150 characters."));
        }

        var scopeError = await ValidateRequestedBranchAsync(request.BranchId);
        if (scopeError is not null)
            return Result<UserResponse>.Failure(scopeError);

        await using var branchTransaction = request.BranchId is Guid requestedBranchId
            ? await _identityTransaction.BeginAsync()
            : null;
        if (request.BranchId is Guid branchId)
            await AcquireBranchLocksAsync(branchId);

        var branchError = await ValidateBranchAsync(request.BranchId);
        if (branchError is not null)
            return Result<UserResponse>.Failure(branchError);

        var user = new ApplicationUser
        {
            UserName = userName,
            Email = email,
            DisplayName = displayName,
            BranchId = request.BranchId,
            IsActive = true,
            CreatedAtUtc = _clock.UtcNow,
            CreatedBy = _currentUser.UserId?.ToString()
        };

        var result = await _userManager.CreateAsync(
            user,
            password);

        if (!result.Succeeded)
        {
            var description = string.Join(
                "; ",
                result.Errors.Select(error => error.Description));

            return Result<UserResponse>.Failure(
                new Error("Identity.UserCreationFailed", description));
        }

        if (branchTransaction is not null)
            await branchTransaction.CommitAsync();

        return Result<UserResponse>.Success(
            new UserResponse(
                user.Id,
                user.UserName!,
                user.DisplayName,
                user.Email!,
                user.BranchId,
                user.IsActive,
                user.CreatedAtUtc));
    }
    public async Task<Result<UserResponse>> GetUserByIdAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result<UserResponse>.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
        }

        var accessError = await ValidateTargetUserAccessAsync(user);
        if (accessError is not null)
            return Result<UserResponse>.Failure(accessError);

        return Result<UserResponse>.Success(
            new UserResponse(
                user.Id,
                user.UserName!,
                user.DisplayName,
                user.Email!,
                user.BranchId,
                user.IsActive,
                user.CreatedAtUtc));
    }
    public async Task<Result<UserResponse>> UpdateUserAsync(
    Guid userId,
    UpdateUserRequest request)
    {
        if (request is null)
        {
            return Result<UserResponse>.Failure(
                new Error("Identity.InvalidUserRequest", "A user request is required."));
        }

        var email = request.Email?.Trim();
        if (string.IsNullOrWhiteSpace(email) || email.Length > 256 ||
            !MailAddress.TryCreate(email, out var parsedEmail) ||
            !string.Equals(parsedEmail.Address, email, StringComparison.OrdinalIgnoreCase))
        {
            return Result<UserResponse>.Failure(
                new Error("Identity.InvalidEmail", "A valid email address is required."));
        }

        var displayName = request.DisplayName?.Trim();
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 150)
        {
            return Result<UserResponse>.Failure(
                new Error(
                    "Identity.InvalidDisplayName",
                    "Display name is required and must not exceed 150 characters."));
        }

        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result<UserResponse>.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
        }

        var accessError = await ValidateTargetUserAccessAsync(user);
        if (accessError is not null)
            return Result<UserResponse>.Failure(accessError);

        var branchScopeError = await ValidateRequestedBranchAsync(request.BranchId);
        if (branchScopeError is not null)
            return Result<UserResponse>.Failure(branchScopeError);

        var branchChanged = user.BranchId != request.BranchId;
        await using var transaction = branchChanged
            ? await _identityTransaction.BeginAsync()
            : null;

        if (branchChanged)
        {
            var branchIds = new[] { user.BranchId, request.BranchId }
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .Distinct()
                .OrderBy(id => id)
                .ToArray();

            foreach (var branchId in branchIds)
                await AcquireBranchLocksAsync(branchId);
        }

        var branchError = await ValidateBranchAssignmentAsync(user, request.BranchId);
        if (branchError is not null)
            return Result<UserResponse>.Failure(branchError);

        user.DisplayName = displayName;
        user.Email = email;
        user.BranchId = request.BranchId;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.UpdatedAtUtc = _clock.UtcNow;
        user.UpdatedBy = _currentUser.UserId?.ToString();

        var result = await _userManager.UpdateAsync(user);

        if (!result.Succeeded)
        {
            var description = string.Join(
                "; ",
                result.Errors.Select(error => error.Description));

            return Result<UserResponse>.Failure(
                new Error("Identity.UserUpdateFailed", description));
        }

        if (branchChanged)
        {
            await RevokeActiveRefreshTokensAsync(userId);
            await transaction!.CommitAsync();
        }

        return Result<UserResponse>.Success(
            new UserResponse(
                user.Id,
                user.UserName!,
                user.DisplayName,
                user.Email!,
                user.BranchId,
                user.IsActive,
                user.CreatedAtUtc));
    }
    public async Task<Result> DeactivateUserAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
        }

        var accessError = await ValidateTargetUserAccessAsync(user);
        if (accessError is not null)
            return Result.Failure(accessError);

        if (_currentUser.UserId == userId)
        {
            return Result.Failure(new Error(
                "Identity.CannotDeactivateSelf",
                "You cannot deactivate your own account."));
        }

        await using var transaction = await _identityTransaction.BeginAsync(
            System.Data.IsolationLevel.Serializable);
        await _identityTransaction.AcquireApplicationLockAsync(
            "StoreX:LastActiveAdmin");

        user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return Result.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
        }

        accessError = await ValidateTargetUserAccessAsync(user);
        if (accessError is not null)
            return Result.Failure(accessError);

        if (await IsLastActiveAdminAsync(user))
        {
            return Result.Failure(
                new Error(
                    "Identity.CannotDeactivateLastAdmin",
                    "Cannot deactivate the last active administrator."));
        }

        user.IsActive = false;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.UpdatedAtUtc = _clock.UtcNow;
        user.UpdatedBy = _currentUser.UserId?.ToString();

        var tokens = await _refreshTokenStore.GetUnrevokedByUserIdAsync(userId);

        foreach (var token in tokens)
        {
            token.RevokedAtUtc = _clock.UtcNow;
        }

        var result = await _userManager.UpdateAsync(user);

        if (!result.Succeeded)
        {
            var description = string.Join(
                "; ",
                result.Errors.Select(error => error.Description));

            return Result.Failure(
                new Error("Identity.UserDeactivationFailed", description));
        }

        await _refreshTokenStore.SaveChangesAsync();
        await transaction.CommitAsync();

        return Result.Success();
    }
    public async Task<Result> ActivateUserAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
        }

        var accessError = await ValidateTargetUserAccessAsync(user);
        if (accessError is not null)
            return Result.Failure(accessError);

        var branchError = await ValidateBranchAssignmentAsync(user, user.BranchId);
        if (branchError is not null)
            return Result.Failure(branchError);

        user.IsActive = true;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.UpdatedAtUtc = _clock.UtcNow;
        user.UpdatedBy = _currentUser.UserId?.ToString();

        var result = await _userManager.UpdateAsync(user);

        if (!result.Succeeded)
        {
            var description = string.Join(
                "; ",
                result.Errors.Select(error => error.Description));

            return Result.Failure(
                new Error("Identity.UserActivationFailed", description));
        }

        return Result.Success();
    }
    public async Task<Result> ArchiveUserAsync(Guid userId)
    {
        if (_currentUser.UserId == userId)
        {
            return Result.Failure(
                new Error("Identity.CannotArchiveSelf",
                    "You cannot archive your own account."));
        }

        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
        }

        var accessError = await ValidateTargetUserAccessAsync(user);
        if (accessError is not null)
            return Result.Failure(accessError);

        await using var transaction = await _identityTransaction.BeginAsync(
            System.Data.IsolationLevel.Serializable);
        await _identityTransaction.AcquireApplicationLockAsync(
            "StoreX:LastActiveAdmin");

        user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return Result.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
        }

        accessError = await ValidateTargetUserAccessAsync(user);
        if (accessError is not null)
            return Result.Failure(accessError);

        if (await IsLastActiveAdminAsync(user))
        {
            return Result.Failure(
                new Error(
                    "Identity.CannotArchiveLastAdmin",
                    "Cannot archive the last active administrator."));
        }

        user.IsActive = false;
        user.IsDeleted = true;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.DeletedAtUtc = _clock.UtcNow;
        user.DeletedBy = _currentUser.UserId?.ToString();
        user.UpdatedAtUtc = _clock.UtcNow;
        user.UpdatedBy = _currentUser.UserId?.ToString();

        var result = await _userManager.UpdateAsync(user);

        if (!result.Succeeded)
        {
            var description = string.Join(
                "; ",
                result.Errors.Select(error => error.Description));

            return Result.Failure(
                new Error("Identity.UserArchiveFailed", description));
        }

        var tokens =
            await _refreshTokenStore.GetUnrevokedByUserIdIncludingDeletedAsync(
                userId);

        foreach (var token in tokens)
        {
            token.RevokedAtUtc = _clock.UtcNow;
        }

        await _refreshTokenStore.SaveChangesAsync();
        await transaction.CommitAsync();

        return Result.Success();
    }
    public async Task<Result> RestoreUserAsync(Guid userId)
    {
        var user = await _userQuery.FindIncludingDeletedAsync(userId);

        if (user is null)
        {
            return Result.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
        }

        var accessError = await ValidateTargetUserAccessAsync(user);
        if (accessError is not null)
            return Result.Failure(accessError);

        if (!user.IsDeleted)
        {
            return Result.Failure(
                new Error("Identity.UserNotArchived", "User is not archived."));
        }

        var branchError = await ValidateBranchAssignmentAsync(user, user.BranchId);
        if (branchError is not null)
            return Result.Failure(branchError);

        user.IsDeleted = false;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.DeletedAtUtc = null;
        user.DeletedBy = null;
        user.IsActive = true;
        user.UpdatedAtUtc = _clock.UtcNow;
        user.UpdatedBy = _currentUser.UserId?.ToString();

        var result = await _userManager.UpdateAsync(user);

        if (!result.Succeeded)
        {
            var description = string.Join(
                "; ",
                result.Errors.Select(error => error.Description));

            return Result.Failure(
                new Error("Identity.UserRestoreFailed", description));
        }

        return Result.Success();
    }
    public async Task<IReadOnlyList<UserResponse>> GetUsersAsync()
    {
        var isAdmin = await IsCurrentUserAdminAsync();
        return await _userQuery.GetAllActiveAsync(_currentUser.BranchId, isAdmin);
    }
    public async Task<Result> AssignRoleAsync(Guid userId, string roleName)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
        }

        var accessError = await ValidateTargetUserAccessAsync(user);
        if (accessError is not null)
            return Result.Failure(accessError);

        if (roleName != IdentityRoles.Admin &&
            roleName != IdentityRoles.Employee)
        {
            return Result.Failure(
                new Error("Identity.InvalidRole", "Invalid role name."));
        }

        if (roleName == IdentityRoles.Admin && !await IsCurrentUserAdminAsync())
        {
            return Result.Failure(new Error(
                "Identity.AdminRoleAssignmentDenied",
                "Only an administrator can assign the Admin role."));
        }

        var role = await _roleManager.FindByNameAsync(roleName);

        if (role is null)
        {
            return Result.Failure(
                new Error("Identity.RoleNotFound", "Role was not found."));
        }

        if (!role.IsActive)
        {
            return Result.Failure(
                new Error("Identity.RoleInactive", "Cannot assign an inactive role."));
        }

        if (user.BranchId is null)
        {
            if (roleName != IdentityRoles.Admin)
            {
                return Result.Failure(
                    new Error(
                        "Identity.BranchRequired",
                        "A branch is required before assigning a non-administrator role."));
            }
        }
        else
        {
            var branchError = await ValidateBranchAsync(user.BranchId);
            if (branchError is not null)
                return Result.Failure(branchError);
        }

        if (await _userManager.IsInRoleAsync(user, roleName))
        {
            return Result.Success();
        }

        await using var transaction = await _identityTransaction.BeginAsync();

        var result = await _userManager.AddToRoleAsync(user, roleName);

        if (!result.Succeeded)
        {
            return Result.Failure(
                new Error(
                    "Identity.RoleAssignmentFailed",
                    string.Join(", ", result.Errors.Select(error => error.Description))));
        }

        user.SecurityStamp = Guid.NewGuid().ToString("N");
        var stampUpdate = await _userManager.UpdateAsync(user);
        if (!stampUpdate.Succeeded)
        {
            return Result.Failure(
                new Error(
                    "Identity.RoleAssignmentFailed",
                    string.Join(", ", stampUpdate.Errors.Select(error => error.Description))));
        }

        await RevokeActiveRefreshTokensAsync(userId);
        await transaction.CommitAsync();

        return Result.Success();
    }
    public async Task<Result> RemoveRoleAsync(Guid userId, string roleName)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
        }

        var accessError = await ValidateTargetUserAccessAsync(user);
        if (accessError is not null)
            return Result.Failure(accessError);

        if (roleName != IdentityRoles.Admin &&
            roleName != IdentityRoles.Employee)
        {
            return Result.Failure(
                new Error("Identity.InvalidRole", "Invalid role name."));
        }

        if (roleName == IdentityRoles.Admin && !await IsCurrentUserAdminAsync())
        {
            return Result.Failure(new Error(
                "Identity.AdminRoleRemovalDenied",
                "Only an administrator can remove the Admin role."));
        }

        if (!await _userManager.IsInRoleAsync(user, roleName))
            return Result.Success();

        if (roleName == IdentityRoles.Admin && user.IsActive)
        {
            await using var transaction = await _identityTransaction.BeginAsync(
                System.Data.IsolationLevel.Serializable);
        await _identityTransaction.AcquireApplicationLockAsync(
            "StoreX:LastActiveAdmin");

            user = await _userManager.FindByIdAsync(userId.ToString());
            if (user is null)
            {
                return Result.Failure(
                    new Error("Identity.UserNotFound", "User was not found."));
            }

            accessError = await ValidateTargetUserAccessAsync(user);
            if (accessError is not null)
                return Result.Failure(accessError);

            if (!user.IsActive ||
                !await _userManager.IsInRoleAsync(user, IdentityRoles.Admin))
            {
                return Result.Success();
            }

            if (await IsLastActiveAdminAsync(user))
            {
                return Result.Failure(
                    new Error(
                        "Identity.CannotRemoveLastAdmin",
                        "Cannot remove the Admin role from the last active administrator."));
            }

            var adminRemoval = await _userManager.RemoveFromRoleAsync(
                user,
                IdentityRoles.Admin);

            if (!adminRemoval.Succeeded)
            {
                return Result.Failure(
                    new Error(
                        "Identity.RoleRemovalFailed",
                        string.Join(", ", adminRemoval.Errors.Select(error => error.Description))));
            }

            user.SecurityStamp = Guid.NewGuid().ToString("N");
            var adminStampUpdate = await _userManager.UpdateAsync(user);
            if (!adminStampUpdate.Succeeded)
            {
                return Result.Failure(
                    new Error(
                        "Identity.RoleRemovalFailed",
                        string.Join(", ", adminStampUpdate.Errors.Select(error => error.Description))));
            }

            await RevokeActiveRefreshTokensAsync(userId);
            await transaction.CommitAsync();
            return Result.Success();
        }

        await using var roleRemovalTransaction =
            await _identityTransaction.BeginAsync();

        var result = await _userManager.RemoveFromRoleAsync(user, roleName);

        if (!result.Succeeded)
        {
            return Result.Failure(
                new Error(
                    "Identity.RoleRemovalFailed",
                    string.Join(", ", result.Errors.Select(error => error.Description))));
        }

        user.SecurityStamp = Guid.NewGuid().ToString("N");
        var regularStampUpdate = await _userManager.UpdateAsync(user);
        if (!regularStampUpdate.Succeeded)
        {
            return Result.Failure(
                new Error(
                    "Identity.RoleRemovalFailed",
                    string.Join(", ", regularStampUpdate.Errors.Select(error => error.Description))));
        }

        await RevokeActiveRefreshTokensAsync(userId);
        await roleRemovalTransaction.CommitAsync();

        return Result.Success();
    }
    public async Task<IList<string>> GetUserRolesAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null)
            return new List<string>();

        if (await ValidateTargetUserAccessAsync(user) is not null)
            return new List<string>();

        return await _userManager.GetRolesAsync(user);
    }
    public async Task<IReadOnlyList<Permission>> GetPermissionsAsync()
    {
        return await _permissionStore.GetAllAsync();
    }
    public async Task<Result> AssignPermissionToRoleAsync(
        Guid roleId,
        Guid permissionId)
    {
        if (!await IsCurrentUserAdminAsync())
            return Result.Failure(new Error(
                "Identity.PermissionManagementDenied",
                "Only an administrator can manage role permissions."));

        var role = await _roleManager.FindByIdAsync(roleId.ToString());

        if (role is null)
        {
            return Result.Failure(
                new Error("Identity.RoleNotFound", "Role was not found."));
        }

        if (!role.IsActive)
        {
            return Result.Failure(
                new Error("Identity.RoleInactive", "Cannot assign permissions to an inactive role."));
        }

        if (string.Equals(
                role.Name,
                IdentityRoles.Admin,
                StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure(
                new Error(
                    "Identity.CannotModifyAdminPermissions",
                    "The Admin role automatically receives every system permission."));
        }

        var permission = await _permissionStore.GetByIdAsync(permissionId);

        if (permission is null)
        {
            return Result.Failure(
                new Error("Identity.PermissionNotFound", "Permission was not found."));
        }

        var alreadyAssigned = await _permissionStore.IsAssignedAsync(
            roleId,
            permissionId);

        if (alreadyAssigned)
            return Result.Success();

        _permissionStore.AddToRole(roleId, permissionId);

        await _permissionStore.SaveChangesAsync();

        return Result.Success();
    }
    public async Task<Result> RemovePermissionFromRoleAsync(
        Guid roleId,
        Guid permissionId)
    {
        if (!await IsCurrentUserAdminAsync())
            return Result.Failure(new Error(
                "Identity.PermissionManagementDenied",
                "Only an administrator can manage role permissions."));

        var role = await _roleManager.FindByIdAsync(roleId.ToString());

        if (role is null)
        {
            return Result.Failure(
                new Error("Identity.RoleNotFound", "Role was not found."));
        }

        if (string.Equals(
                role.Name,
                IdentityRoles.Admin,
                StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure(
                new Error(
                    "Identity.CannotModifyAdminPermissions",
                    "The Admin role always receives every system permission."));
        }

        var rolePermission = await _permissionStore.GetRolePermissionAsync(
            roleId,
            permissionId);

        if (rolePermission is null)
        {
            return Result.Failure(
                new Error(
                    "Identity.RolePermissionNotFound",
                    "Permission is not assigned to this role."));
        }

        _permissionStore.RemoveFromRole(rolePermission);

        await _permissionStore.SaveChangesAsync();

        return Result.Success();
    }
    public async Task<IReadOnlyList<Permission>> GetRolePermissionsAsync(
        Guid roleId)
    {
        return await _permissionStore.GetByRoleIdAsync(roleId);
    }

    private async Task AcquireBranchLocksAsync(Guid branchId)
    {
        await _identityTransaction.AcquireApplicationLockAsync(
            $"StoreX:BranchAssignment:{branchId:N}");
    }

    private async Task<bool> IsCurrentUserAdminAsync()
    {
        if (_currentUser.UserId is not Guid currentUserId)
            return false;

        var currentUser = await _userManager.FindByIdAsync(currentUserId.ToString());
        if (currentUser is null || !currentUser.IsActive || currentUser.IsDeleted)
            return false;

        var roles = await _userManager.GetRolesAsync(currentUser);
        return roles.Contains(IdentityRoles.Admin, StringComparer.OrdinalIgnoreCase);
    }

    private async Task<Error?> ValidateRequestedBranchAsync(Guid? branchId)
    {
        if (await IsCurrentUserAdminAsync())
            return null;

        if (_currentUser.BranchId is not Guid currentBranchId || branchId != currentBranchId)
            return new Error("Identity.BranchAccessDenied",
                "You can only manage users within your assigned branch.");

        return null;
    }

    private async Task<Error?> ValidateTargetUserAccessAsync(ApplicationUser targetUser)
    {
        if (await IsCurrentUserAdminAsync())
            return null;

        if (_currentUser.BranchId is not Guid currentBranchId || targetUser.BranchId != currentBranchId)
            return new Error("Identity.BranchAccessDenied",
                "You can only manage users within your assigned branch.");

        // Branch-scoped users must never manage administrator accounts.
        var targetRoles = await _userManager.GetRolesAsync(targetUser);
        if (targetRoles.Contains(IdentityRoles.Admin, StringComparer.OrdinalIgnoreCase))
            return new Error("Identity.AdminAccountAccessDenied",
                "Only an administrator can manage an administrator account.");

        return null;
    }

    private async Task RevokeActiveRefreshTokensAsync(Guid userId)
    {
        var tokens = await _refreshTokenStore.GetUnrevokedByUserIdAsync(userId);
        var revokedAtUtc = _clock.UtcNow;

        foreach (var token in tokens)
            token.RevokedAtUtc = revokedAtUtc;

        if (tokens.Count > 0)
            await _refreshTokenStore.SaveChangesAsync();
    }

    private async Task<bool> IsLastActiveAdminAsync(ApplicationUser user)
    {
        if (!user.IsActive)
            return false;

        var roles = await _userManager.GetRolesAsync(user);
        if (!roles.Contains(IdentityRoles.Admin, StringComparer.OrdinalIgnoreCase))
            return false;

        var activeAdminCount = await _userQuery.CountActiveAdminsAsync();
        return activeAdminCount <= 1;
    }

    private async Task<Error?> ValidateBranchAssignmentAsync(
        ApplicationUser user,
        Guid? branchId)
    {
        var roles = await _userManager.GetRolesAsync(user);
        var requiresBranch = roles.Any(role => role != IdentityRoles.Admin);

        if (branchId is null && requiresBranch)
        {
            return new Error(
                "Identity.BranchRequired",
                "A branch is required for users assigned to non-administrator roles.");
        }

        return await ValidateBranchAsync(branchId);
    }

    private async Task<Error?> ValidateBranchAsync(Guid? branchId)
    {
        if (branchId is null)
            return null;

        var branch = await _branchLookup.FindByIdAsync(branchId.Value);

        if (branch is null)
        {
            return new Error(
                "Identity.BranchNotFound",
                "Branch was not found.");
        }

        if (!branch.IsActive)
        {
            return new Error(
                "Identity.BranchInactive",
                "Cannot assign a user to an inactive branch.");
        }

        return null;
    }
}
