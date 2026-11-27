using Microsoft.AspNetCore.Identity;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Shared;
using StoreX.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace StoreX.Api.Modules.Identity.Application;

public sealed class UserManagementService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IIdentityUserQuery _userQuery;
    private readonly IRefreshTokenStore _refreshTokenStore;
    private readonly IIdentityTransaction _identityTransaction;
    private readonly StoreXDbContext _dbContext;

    public UserManagementService(
     UserManager<ApplicationUser> userManager,
     IClock clock,
     ICurrentUser currentUser,
     IIdentityUserQuery userQuery,
     IRefreshTokenStore refreshTokenStore,
     IIdentityTransaction identityTransaction,
     StoreXDbContext dbContext)
    {
        _userManager = userManager;
        _clock = clock;
        _currentUser = currentUser;
        _userQuery = userQuery;
        _refreshTokenStore = refreshTokenStore;
        _identityTransaction = identityTransaction;
        _dbContext = dbContext;
    }
    public async Task<Result<UserResponse>> CreateUserAsync(
    CreateUserRequest request)
    {
        var user = new ApplicationUser
        {
            UserName = request.UserName,
            Email = request.Email,
            DisplayName = request.DisplayName,
            BranchId = request.BranchId,
            IsActive = true,
            CreatedAtUtc = _clock.UtcNow,
            CreatedBy = _currentUser.UserId?.ToString()
        };

        var result = await _userManager.CreateAsync(
            user,
            request.Password);

        if (!result.Succeeded)
        {
            var description = string.Join(
                "; ",
                result.Errors.Select(error => error.Description));

            return Result<UserResponse>.Failure(
                new Error("Identity.UserCreationFailed", description));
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
    public async Task<Result<UserResponse>> GetUserByIdAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result<UserResponse>.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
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
    public async Task<Result<UserResponse>> UpdateUserAsync(
    Guid userId,
    UpdateUserRequest request)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result<UserResponse>.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
        }

        user.DisplayName = request.DisplayName;
        user.Email = request.Email;
        user.BranchId = request.BranchId;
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

        await using var transaction = await _identityTransaction.BeginAsync();

        user.IsActive = false;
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

        var roles = await _userManager.GetRolesAsync(user);

        if (user.IsActive && roles.Contains(IdentityRoles.Admin))
        {
            var admins = await _userManager.GetUsersInRoleAsync(
                IdentityRoles.Admin);

            var activeAdminsCount = admins.Count(admin => admin.IsActive);

            if (activeAdminsCount <= 1)
            {
                return Result.Failure(
                    new Error(
                        "Identity.CannotArchiveLastAdmin",
                        "Cannot archive the last active administrator."));
            }
        }

        await using var transaction = await _identityTransaction.BeginAsync();

        user.IsActive = false;
        user.IsDeleted = true;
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

        if (!user.IsDeleted)
        {
            return Result.Failure(
                new Error("Identity.UserNotArchived", "User is not archived."));
        }

        user.IsDeleted = false;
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
        return await _userQuery.GetAllActiveAsync();
    }
    public async Task<Result> AssignRoleAsync(Guid userId, string roleName)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result.Failure(
                new Error("Identity.UserNotFound", "User was not found."));
        }

        if (roleName != IdentityRoles.Admin &&
            roleName != IdentityRoles.Employee)
        {
            return Result.Failure(
                new Error("Identity.InvalidRole", "Invalid role name."));
        }

        if (!await _dbContext.Roles.AnyAsync(role => role.Name == roleName))
        {
            return Result.Failure(
                new Error("Identity.RoleNotFound", "Role was not found."));
        }

        if (await _userManager.IsInRoleAsync(user, roleName))
        {
            return Result.Success();
        }

        var result = await _userManager.AddToRoleAsync(user, roleName);

        if (!result.Succeeded)
        {
            return Result.Failure(
                new Error(
                    "Identity.RoleAssignmentFailed",
                    string.Join(", ", result.Errors.Select(error => error.Description))));
        }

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

        if (roleName != IdentityRoles.Admin &&
            roleName != IdentityRoles.Employee)
        {
            return Result.Failure(
                new Error("Identity.InvalidRole", "Invalid role name."));
        }
        if (roleName == IdentityRoles.Admin && user.IsActive)
        {
            var admins = await _userManager.GetUsersInRoleAsync(
                IdentityRoles.Admin);

            var activeAdminsCount = admins.Count(admin => admin.IsActive);

            if (activeAdminsCount <= 1)
            {
                return Result.Failure(
                    new Error(
                        "Identity.CannotRemoveLastAdmin",
                        "Cannot remove the Admin role from the last active administrator."));
            }
        }

        if (!await _userManager.IsInRoleAsync(user, roleName))
        {
            return Result.Success();
        }

        var result = await _userManager.RemoveFromRoleAsync(user, roleName);

        if (!result.Succeeded)
        {
            return Result.Failure(
                new Error(
                    "Identity.RoleRemovalFailed",
                    string.Join(", ", result.Errors.Select(error => error.Description))));
        }

        return Result.Success();
    }
    public async Task<IList<string>> GetUserRolesAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user is null)
            return new List<string>();

        return await _userManager.GetRolesAsync(user);
    }
    public async Task<IReadOnlyList<Permission>> GetPermissionsAsync()
    {
        return await _dbContext.Set<Permission>()
            .AsNoTracking()
            .OrderBy(permission => permission.Code)
            .ToListAsync();
    }
    public async Task<Result> AssignPermissionToRoleAsync(
    Guid roleId,
    Guid permissionId)
    {
        var role = await _dbContext.Roles
            .FirstOrDefaultAsync(role => role.Id == roleId);

        if (role is null)
        {
            return Result.Failure(
                new Error("Identity.RoleNotFound", "Role was not found."));
        }

        var permission = await _dbContext.Set<Permission>()
            .FirstOrDefaultAsync(permission => permission.Id == permissionId);

        if (permission is null)
        {
            return Result.Failure(
                new Error("Identity.PermissionNotFound", "Permission was not found."));
        }

        var alreadyAssigned = await _dbContext.Set<RolePermission>()
            .AnyAsync(rp =>
                rp.RoleId == roleId &&
                rp.PermissionId == permissionId);

        if (alreadyAssigned)
            return Result.Success();

        _dbContext.Set<RolePermission>().Add(new RolePermission
        {
            RoleId = roleId,
            PermissionId = permissionId
        });

        await _dbContext.SaveChangesAsync();

        return Result.Success();
    }
    public async Task<Result> RemovePermissionFromRoleAsync(
    Guid roleId,
    Guid permissionId)
    {
        var rolePermission = await _dbContext.Set<RolePermission>()
            .FirstOrDefaultAsync(rp =>
                rp.RoleId == roleId &&
                rp.PermissionId == permissionId);

        if (rolePermission is null)
        {
            return Result.Failure(
                new Error(
                    "Identity.RolePermissionNotFound",
                    "Permission is not assigned to this role."));
        }

        _dbContext.Set<RolePermission>().Remove(rolePermission);

        await _dbContext.SaveChangesAsync();

        return Result.Success();
    }
    public async Task<IReadOnlyList<Permission>> GetRolePermissionsAsync(
    Guid roleId)
    {
        return await _dbContext.Set<RolePermission>()
            .AsNoTracking()
            .Where(rp => rp.RoleId == roleId)
            .Select(rp => rp.Permission)
            .OrderBy(permission => permission.Code)
            .ToListAsync();
    }
}

