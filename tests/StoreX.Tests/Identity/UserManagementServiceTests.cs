using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using StoreX.Api.Modules.Identity.Application;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Tests.Identity;

public class UserManagementServiceTests
{
    private readonly Mock<UserManager<ApplicationUser>> _userManager;
    private readonly Mock<IBranchLookup> _branchLookup;
    private readonly Mock<RoleManager<ApplicationRole>> _roleManager;
    private readonly Mock<IIdentityPermissionStore> _permissionStore;
    private readonly Mock<IRefreshTokenStore> _refreshTokenStore;
    private readonly Mock<IIdentityTransaction> _identityTransaction;
    private readonly Mock<IIdentityTransactionScope> _transactionScope;
    private readonly Mock<IClock> _clock;
    private readonly Mock<ICurrentUser> _currentUser;
    private readonly Mock<IIdentityUserQuery> _userQuery;
    private readonly UserManagementService _service;

    public UserManagementServiceTests()
    {
        var userStore = new Mock<IUserStore<ApplicationUser>>();

        _userManager = new Mock<UserManager<ApplicationUser>>(
            userStore.Object,
            Options.Create(new IdentityOptions()),
            new PasswordHasher<ApplicationUser>(),
            Array.Empty<IUserValidator<ApplicationUser>>(),
            Array.Empty<IPasswordValidator<ApplicationUser>>(),
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            Mock.Of<IServiceProvider>(),
            NullLogger<UserManager<ApplicationUser>>.Instance);

        _userManager
            .Setup(x => x.GetRolesAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(new List<string>());

        _userManager
            .Setup(x => x.UpdateAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(IdentityResult.Success);

        var roleStore = new Mock<IRoleStore<ApplicationRole>>();

        _roleManager = new Mock<RoleManager<ApplicationRole>>(
            roleStore.Object,
            Array.Empty<IRoleValidator<ApplicationRole>>(),
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            NullLogger<RoleManager<ApplicationRole>>.Instance);

        _clock = new Mock<IClock>();
        _clock.Setup(x => x.UtcNow)
            .Returns(new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc));

        _currentUser = new Mock<ICurrentUser>();
        var currentUserId = Guid.NewGuid();
        _currentUser.Setup(x => x.UserId).Returns(currentUserId);

        var currentAdmin = new ApplicationUser
        {
            Id = currentUserId,
            UserName = "test-admin",
            IsActive = true
        };
        _userManager.Setup(x => x.FindByIdAsync(currentUserId.ToString()))
            .ReturnsAsync(currentAdmin);
        _userManager.Setup(x => x.GetRolesAsync(currentAdmin))
            .ReturnsAsync(new List<string> { IdentityRoles.Admin });

        _branchLookup = new Mock<IBranchLookup>();
        _refreshTokenStore = new Mock<IRefreshTokenStore>();
        _refreshTokenStore
            .Setup(x => x.GetUnrevokedByUserIdAsync(
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<RefreshToken>());
        _identityTransaction = new Mock<IIdentityTransaction>();
        _transactionScope = new Mock<IIdentityTransactionScope>();

        _identityTransaction
            .Setup(x => x.BeginAsync(
                It.IsAny<System.Data.IsolationLevel>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(_transactionScope.Object);
        _identityTransaction
            .Setup(x => x.AcquireApplicationLockAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _permissionStore = new Mock<IIdentityPermissionStore>();
        _userQuery = new Mock<IIdentityUserQuery>();

        _service = new UserManagementService(
            _userManager.Object,
            _roleManager.Object,
            _clock.Object,
            _currentUser.Object,
            _userQuery.Object,
            _refreshTokenStore.Object,
            _identityTransaction.Object,
            _permissionStore.Object,
            _branchLookup.Object);
    }

    [Fact]
    public async Task GetUsersAsync_ForBranchScopedUser_ShouldRequestOnlyOwnBranch()
    {
        var currentUserId = _currentUser.Object.UserId!.Value;
        var currentBranchId = Guid.NewGuid();
        var employee = new ApplicationUser
        {
            Id = currentUserId,
            UserName = "branch-user",
            BranchId = currentBranchId,
            IsActive = true
        };
        _userManager.Setup(x => x.FindByIdAsync(currentUserId.ToString()))
            .ReturnsAsync(employee);
        _userManager.Setup(x => x.GetRolesAsync(employee))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });
        _currentUser.Setup(x => x.BranchId).Returns(currentBranchId);

        _userQuery.Setup(x => x.GetAllActiveAsync(
                currentBranchId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<UserResponse>());

        await _service.GetUsersAsync();

        _userQuery.Verify(x => x.GetAllActiveAsync(
            currentBranchId, false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetUserByIdAsync_ForAdmin_ShouldAllowDifferentBranch()
    {
        var targetId = Guid.NewGuid();
        var target = new ApplicationUser
        {
            Id = targetId,
            UserName = "remote-branch-user",
            BranchId = Guid.NewGuid()
        };
        _userManager.Setup(x => x.FindByIdAsync(targetId.ToString()))
            .ReturnsAsync(target);

        var result = await _service.GetUserByIdAsync(targetId);

        Assert.True(result.IsSuccess);
        Assert.Equal(targetId, result.Value!.Id);
    }

    [Fact]
    public async Task GetUserByIdAsync_ForDifferentBranch_ShouldBeDenied()
    {
        var targetId = Guid.NewGuid();
        var currentBranchId = Guid.NewGuid();
        var target = new ApplicationUser
        {
            Id = targetId,
            UserName = "other-branch",
            BranchId = Guid.NewGuid()
        };
        var callerId = _currentUser.Object.UserId!.Value;
        var caller = new ApplicationUser
        {
            Id = callerId,
            UserName = "branch-user",
            BranchId = currentBranchId,
            IsActive = true
        };
        _userManager.Setup(x => x.FindByIdAsync(callerId.ToString()))
            .ReturnsAsync(caller);
        _userManager.Setup(x => x.GetRolesAsync(caller))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });
        _currentUser.Setup(x => x.BranchId).Returns(currentBranchId);
        _userManager.Setup(x => x.FindByIdAsync(targetId.ToString()))
            .ReturnsAsync(target);

        var result = await _service.GetUserByIdAsync(targetId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchAccessDenied", result.Error.Code);
    }

    [Fact]
    public async Task BranchScopedUser_CannotMutateOrManageUsersFromAnotherBranch()
    {
        var callerId = _currentUser.Object.UserId!.Value;
        var callerBranchId = Guid.NewGuid();
        var otherBranchId = Guid.NewGuid();
        var targetId = Guid.NewGuid();

        var caller = new ApplicationUser
        {
            Id = callerId,
            UserName = "branch-employee",
            BranchId = callerBranchId,
            IsActive = true
        };
        var target = new ApplicationUser
        {
            Id = targetId,
            UserName = "other-branch-user",
            DisplayName = "Original",
            Email = "original@storex.test",
            BranchId = otherBranchId,
            IsActive = true
        };

        _currentUser.Setup(x => x.BranchId).Returns(callerBranchId);
        _userManager.Setup(x => x.FindByIdAsync(callerId.ToString()))
            .ReturnsAsync(caller);
        _userManager.Setup(x => x.GetRolesAsync(caller))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });
        _userManager.Setup(x => x.FindByIdAsync(targetId.ToString()))
            .ReturnsAsync(target);
        _userQuery.Setup(x => x.FindIncludingDeletedAsync(
                targetId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(target);

        var update = await _service.UpdateUserAsync(
            targetId,
            new UpdateUserRequest("Changed", "changed@storex.test", otherBranchId));
        var deactivate = await _service.DeactivateUserAsync(targetId);
        var activate = await _service.ActivateUserAsync(targetId);
        var archive = await _service.ArchiveUserAsync(targetId);
        var restore = await _service.RestoreUserAsync(targetId);
        var assignRole = await _service.AssignRoleAsync(targetId, IdentityRoles.Employee);
        var removeRole = await _service.RemoveRoleAsync(targetId, IdentityRoles.Employee);
        var roles = await _service.GetUserRolesAsync(targetId);

        Assert.All(
            new[] { update.Error, deactivate.Error, activate.Error, archive.Error,
                restore.Error, assignRole.Error, removeRole.Error },
            error => Assert.Equal("Identity.BranchAccessDenied", error!.Code));
        Assert.Empty(roles);
        Assert.Equal("Original", target.DisplayName);
        Assert.Equal("original@storex.test", target.Email);
        Assert.True(target.IsActive);
        Assert.False(target.IsDeleted);
        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
        _userManager.Verify(
            x => x.AddToRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
        _userManager.Verify(
            x => x.RemoveFromRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
        _identityTransaction.Verify(
            x => x.BeginAsync(
                It.IsAny<System.Data.IsolationLevel>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task UpdateUserAsync_WithBlankDisplayName_ShouldFailBeforeLoadingUser(
        string displayName)
    {
        var result = await _service.UpdateUserAsync(
            Guid.NewGuid(),
            new UpdateUserRequest(displayName, "test@example.com", null));

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.InvalidDisplayName", result.Error.Code);
        _userManager.Verify(
            x => x.FindByIdAsync(It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task UpdateUserAsync_WithDisplayNameLongerThan150Characters_ShouldFail()
    {
        var result = await _service.UpdateUserAsync(
            Guid.NewGuid(),
            new UpdateUserRequest(new string('A', 151), "test@example.com", null));

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.InvalidDisplayName", result.Error.Code);
        _userManager.Verify(
            x => x.FindByIdAsync(It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task CreateUserAsync_WithActiveBranch_ShouldCreateUser()
    {
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        _branchLookup
            .Setup(x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchLookupResponse(
                branchId, "BR01", "Main Branch", true));

        ApplicationUser? createdUser = null;

        _userManager
            .Setup(x => x.CreateAsync(
                It.IsAny<ApplicationUser>(),
                It.IsAny<string>()))
            .Callback<ApplicationUser, string>((user, _) =>
            {
                user.Id = userId;
                createdUser = user;
            })
            .ReturnsAsync(IdentityResult.Success);

        var request = new CreateUserRequest(
            "testuser",
            "Test User",
            "test@example.com",
            "StrongPassword123!",
            branchId);

        var result = await _service.CreateUserAsync(request);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(userId, result.Value.Id);
        Assert.Equal("testuser", result.Value.UserName);
        Assert.Equal("Test User", result.Value.DisplayName);
        Assert.Equal("test@example.com", result.Value.Email);
        Assert.Equal(branchId, result.Value.BranchId);
        Assert.True(result.Value.IsActive);
        Assert.NotNull(createdUser);
        Assert.Equal(
            new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc),
            createdUser.CreatedAtUtc);

        _userManager.Verify(
            x => x.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateUserAsync_WithInvalidDisplayName_ShouldFail(string displayName)
    {
        var request = new CreateUserRequest(
            "testuser",
            displayName,
            "test@example.com",
            "StrongPassword123!",
            null);

        var result = await _service.CreateUserAsync(request);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.InvalidDisplayName", result.Error.Code);
        _userManager.Verify(
            x => x.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task CreateUserAsync_WithDisplayNameLongerThan150Characters_ShouldFail()
    {
        var request = new CreateUserRequest(
            "testuser",
            new string('A', 151),
            "test@example.com",
            "StrongPassword123!",
            null);

        var result = await _service.CreateUserAsync(request);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.InvalidDisplayName", result.Error.Code);
        _userManager.Verify(
            x => x.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task CreateUserAsync_ShouldTrimDisplayNameBeforePersistence()
    {
        ApplicationUser? createdUser = null;
        _userManager
            .Setup(x => x.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .Callback<ApplicationUser, string>((user, _) => createdUser = user)
            .ReturnsAsync(IdentityResult.Success);

        var result = await _service.CreateUserAsync(
            new CreateUserRequest(
                "testuser",
                "  Test User  ",
                "test@example.com",
                "StrongPassword123!",
                null));

        Assert.True(result.IsSuccess);
        Assert.NotNull(createdUser);
        Assert.Equal("Test User", createdUser.DisplayName);
        Assert.Equal("Test User", result.Value!.DisplayName);
    }

    [Fact]
    public async Task CreateUserAsync_WithNonExistingBranch_ShouldFail()
    {
        var branchId = Guid.NewGuid();

        _branchLookup
            .Setup(x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((BranchLookupResponse?)null);

        var request = new CreateUserRequest(
            "testuser",
            "Test User",
            "test@example.com",
            "StrongPassword123!",
            branchId);

        var result = await _service.CreateUserAsync(request);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchNotFound", result.Error.Code);

        _userManager.Verify(
            x => x.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task CreateUserAsync_WithInactiveBranch_ShouldFail()
    {
        var branchId = Guid.NewGuid();

        _branchLookup
            .Setup(x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchLookupResponse(
                branchId, "BR01", "Inactive Branch", false));

        var request = new CreateUserRequest(
            "testuser",
            "Test User",
            "test@example.com",
            "StrongPassword123!",
            branchId);

        var result = await _service.CreateUserAsync(request);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchInactive", result.Error.Code);

        _userManager.Verify(
            x => x.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task CreateUserAsync_WithoutBranch_ShouldCreateUser()
    {
        _userManager
            .Setup(x => x.CreateAsync(
                It.IsAny<ApplicationUser>(),
                It.IsAny<string>()))
            .ReturnsAsync(IdentityResult.Success);

        var request = new CreateUserRequest(
            "testuser",
            "Test User",
            "test@example.com",
            "StrongPassword123!",
            null);

        var result = await _service.CreateUserAsync(request);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Null(result.Value.BranchId);

        _branchLookup.Verify(
            x => x.FindByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);

        _userManager.Verify(
            x => x.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Once);
    }

    [Fact]
    public async Task UpdateUserAsync_WithInactiveBranch_ShouldFailWithoutUpdatingUser()
    {
        var userId = Guid.NewGuid();
        var branchId = Guid.NewGuid();

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "testuser",
            DisplayName = "Original Name",
            Email = "original@example.com",
            BranchId = null
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _branchLookup
            .Setup(x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchLookupResponse(
                branchId, "BR02", "Inactive Branch", false));

        var request = new UpdateUserRequest(
            "Updated Name",
            "updated@example.com",
            branchId);

        var result = await _service.UpdateUserAsync(userId, request);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchInactive", result.Error.Code);

        Assert.Equal("Original Name", user.DisplayName);
        Assert.Equal("original@example.com", user.Email);
        Assert.Null(user.BranchId);

        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
    }

    [Fact]
    public async Task AssignRoleAsync_WithInactiveRole_ShouldFailWithoutAssigningRole()
    {
        var userId = Guid.NewGuid();

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "testuser"
        };

        var role = new ApplicationRole(IdentityRoles.Employee)
        {
            IsActive = false
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _roleManager
            .Setup(x => x.FindByNameAsync(IdentityRoles.Employee))
            .ReturnsAsync(role);

        var result = await _service.AssignRoleAsync(
            userId,
            IdentityRoles.Employee);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.RoleInactive", result.Error.Code);

        _userManager.Verify(
            x => x.AddToRoleAsync(user, IdentityRoles.Employee),
            Times.Never);
    }

    [Fact]
    public async Task AssignRoleAsync_WhenAssigningEmployeeToBranchlessUser_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "branchless-user",
            BranchId = null
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);
        _roleManager
            .Setup(x => x.FindByNameAsync(IdentityRoles.Employee))
            .ReturnsAsync(new ApplicationRole(IdentityRoles.Employee)
            {
                IsActive = true
            });

        var result = await _service.AssignRoleAsync(
            userId,
            IdentityRoles.Employee);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchRequired", result.Error.Code);
        _userManager.Verify(
            x => x.AddToRoleAsync(user, IdentityRoles.Employee),
            Times.Never);
    }

    [Fact]
    public async Task AssignRoleAsync_WhenAssigningAdminToUserWithInactiveBranch_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "admin-inactive-branch",
            BranchId = branchId
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);
        _roleManager
            .Setup(x => x.FindByNameAsync(IdentityRoles.Admin))
            .ReturnsAsync(new ApplicationRole(IdentityRoles.Admin)
            {
                IsActive = true
            });
        _branchLookup
            .Setup(x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchLookupResponse(
                branchId, "BR-INACTIVE", "Inactive Branch", false));

        var result = await _service.AssignRoleAsync(userId, IdentityRoles.Admin);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchInactive", result.Error.Code);
        _userManager.Verify(
            x => x.AddToRoleAsync(user, IdentityRoles.Admin),
            Times.Never);
    }

    [Fact]
    public async Task AssignRoleAsync_WhenAssigningAdminToBranchlessUser_ShouldSucceed()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "central-admin",
            BranchId = null
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);
        _roleManager
            .Setup(x => x.FindByNameAsync(IdentityRoles.Admin))
            .ReturnsAsync(new ApplicationRole(IdentityRoles.Admin)
            {
                IsActive = true
            });
        _userManager
            .Setup(x => x.IsInRoleAsync(user, IdentityRoles.Admin))
            .ReturnsAsync(false);
        _userManager
            .Setup(x => x.AddToRoleAsync(user, IdentityRoles.Admin))
            .ReturnsAsync(IdentityResult.Success);

        var result = await _service.AssignRoleAsync(
            userId,
            IdentityRoles.Admin);

        Assert.True(result.IsSuccess);
        Assert.Null(user.BranchId);
        _branchLookup.Verify(
            x => x.FindByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _userManager.Verify(
            x => x.AddToRoleAsync(user, IdentityRoles.Admin),
            Times.Once);
    }

    [Fact]
    public async Task UpdateUserAsync_WhenEmployeeWouldLoseRequiredBranch_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "employee",
            DisplayName = "Employee",
            Email = "employee@storex.test",
            BranchId = Guid.NewGuid()
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });

        var result = await _service.UpdateUserAsync(
            userId,
            new UpdateUserRequest(
                "Employee",
                "employee@storex.test",
                null));

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchRequired", result.Error.Code);
        Assert.NotNull(user.BranchId);
        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
    }

    [Fact]
    public async Task AssignPermissionToRoleAsync_WhenAlreadyAssigned_ShouldSucceedWithoutDuplicate()
    {
        var roleId = Guid.NewGuid();
        var permissionId = Guid.NewGuid();

        var role = new ApplicationRole(IdentityRoles.Employee)
        {
            Id = roleId,
            IsActive = true
        };

        var permission = new Permission
        {
            Id = permissionId,
            Code = "Users.Read",
            Description = "Read users"
        };

        _roleManager
            .Setup(x => x.FindByIdAsync(roleId.ToString()))
            .ReturnsAsync(role);

        _permissionStore
            .Setup(x => x.GetByIdAsync(permissionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(permission);

        _permissionStore
            .Setup(x => x.IsAssignedAsync(roleId, permissionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await _service.AssignPermissionToRoleAsync(
            roleId,
            permissionId);

        Assert.True(result.IsSuccess);

        _permissionStore.Verify(
            x => x.AddToRole(roleId, permissionId),
            Times.Never);

        _permissionStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task AssignPermissionToRoleAsync_WhenAdminRoleIsTarget_ShouldFail()
    {
        var roleId = Guid.NewGuid();
        var adminRole = new ApplicationRole(IdentityRoles.Admin)
        {
            Id = roleId,
            IsActive = true
        };
        _roleManager
            .Setup(x => x.FindByIdAsync(roleId.ToString()))
            .ReturnsAsync(adminRole);

        var result = await _service.AssignPermissionToRoleAsync(roleId, Guid.NewGuid());

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.CannotModifyAdminPermissions", result.Error.Code);
        _permissionStore.Verify(x => x.AddToRole(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
        _permissionStore.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RemovePermissionFromRoleAsync_WhenNotAssigned_ShouldFailWithoutRemoving()
    {
        var roleId = Guid.NewGuid();
        var permissionId = Guid.NewGuid();
        var role = new ApplicationRole(IdentityRoles.Employee) { Id = roleId };

        _roleManager
            .Setup(x => x.FindByIdAsync(roleId.ToString()))
            .ReturnsAsync(role);
        _permissionStore
            .Setup(x => x.GetRolePermissionAsync(roleId, permissionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((RolePermission?)null);

        var result = await _service.RemovePermissionFromRoleAsync(roleId, permissionId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.RolePermissionNotFound", result.Error.Code);

        _permissionStore.Verify(x => x.RemoveFromRole(It.IsAny<RolePermission>()), Times.Never);
        _permissionStore.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RemovePermissionFromRoleAsync_WhenTargetRoleIsAdmin_ShouldFailWithoutRemoving()
    {
        var roleId = Guid.NewGuid();
        var permissionId = Guid.NewGuid();
        var adminRole = new ApplicationRole(IdentityRoles.Admin) { Id = roleId };

        _roleManager
            .Setup(x => x.FindByIdAsync(roleId.ToString()))
            .ReturnsAsync(adminRole);

        var result = await _service.RemovePermissionFromRoleAsync(roleId, permissionId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.CannotModifyAdminPermissions", result.Error.Code);
        _permissionStore.Verify(
            x => x.GetRolePermissionAsync(
                roleId,
                permissionId,
                It.IsAny<CancellationToken>()),
            Times.Never);
        _permissionStore.Verify(
            x => x.RemoveFromRole(It.IsAny<RolePermission>()),
            Times.Never);
        _permissionStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RemoveRoleAsync_WhenRemovingLastActiveAdmin_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser { Id = userId, UserName = "admin", IsActive = true };

        _userManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync(user);
        _userManager.Setup(x => x.IsInRoleAsync(user, IdentityRoles.Admin)).ReturnsAsync(true);
        _userManager.Setup(x => x.GetRolesAsync(user)).ReturnsAsync(new List<string> { IdentityRoles.Admin });
        _userQuery.Setup(x => x.CountActiveAdminsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var result = await _service.RemoveRoleAsync(userId, IdentityRoles.Admin);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.CannotRemoveLastAdmin", result.Error.Code);

        _userManager.Verify(x => x.RemoveFromRoleAsync(user, IdentityRoles.Admin), Times.Never);
    }

    [Fact]
    public async Task RemoveRoleAsync_WhenAnotherActiveAdminExists_ShouldRemoveRole()
    {
        var userId = Guid.NewGuid();
        var anotherAdminId = Guid.NewGuid();
        var user = new ApplicationUser { Id = userId, UserName = "admin1", IsActive = true };
        var anotherAdmin = new ApplicationUser { Id = anotherAdminId, UserName = "admin2", IsActive = true };

        _userManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync(user);
        _userManager.Setup(x => x.IsInRoleAsync(user, IdentityRoles.Admin)).ReturnsAsync(true);
        _userQuery.Setup(x => x.CountActiveAdminsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(2);
        _userManager.Setup(x => x.RemoveFromRoleAsync(user, IdentityRoles.Admin)).ReturnsAsync(IdentityResult.Success);

        var result = await _service.RemoveRoleAsync(userId, IdentityRoles.Admin);

        Assert.True(result.IsSuccess);
        _userManager.Verify(x => x.RemoveFromRoleAsync(user, IdentityRoles.Admin), Times.Once);
        _identityTransaction.Verify(
            x => x.BeginAsync(
                System.Data.IsolationLevel.Serializable,
                It.IsAny<CancellationToken>()),
            Times.Once);
        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RemoveRoleAsync_WhenUserIsInactiveAdmin_ShouldAllowRemoval()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser { Id = userId, UserName = "inactive-admin", IsActive = false };

        _userManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync(user);
        _userManager.Setup(x => x.IsInRoleAsync(user, IdentityRoles.Admin)).ReturnsAsync(true);
        _userManager.Setup(x => x.RemoveFromRoleAsync(user, IdentityRoles.Admin)).ReturnsAsync(IdentityResult.Success);

        var result = await _service.RemoveRoleAsync(userId, IdentityRoles.Admin);

        Assert.True(result.IsSuccess);
        _userQuery.Verify(x => x.CountActiveAdminsAsync(It.IsAny<CancellationToken>()), Times.Never);
        _userManager.Verify(x => x.RemoveFromRoleAsync(user, IdentityRoles.Admin), Times.Once);
    }

    [Fact]
    public async Task RemoveRoleAsync_WhenIdentityRemovalFails_ShouldReturnFailure()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser { Id = userId, UserName = "employee", IsActive = true };

        _userManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync(user);
        _userManager.Setup(x => x.IsInRoleAsync(user, IdentityRoles.Employee)).ReturnsAsync(true);
        _userManager.Setup(x => x.RemoveFromRoleAsync(user, IdentityRoles.Employee)).ReturnsAsync(IdentityResult.Failed(new IdentityError { Description = "Removal failed." }));

        var result = await _service.RemoveRoleAsync(userId, IdentityRoles.Employee);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.RoleRemovalFailed", result.Error.Code);
        Assert.Contains("Removal failed.", result.Error.Description);
        _userManager.Verify(x => x.RemoveFromRoleAsync(user, IdentityRoles.Employee), Times.Once);
    }

    [Fact]
    public async Task RemoveRoleAsync_WhenUserDoesNotExist_ShouldFail()
    {
        var userId = Guid.NewGuid();

        _userManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync((ApplicationUser?)null);

        var result = await _service.RemoveRoleAsync(userId, IdentityRoles.Employee);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.UserNotFound", result.Error.Code);
        _userManager.Verify(x => x.RemoveFromRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RemoveRoleAsync_WithInvalidRole_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser { Id = userId, UserName = "employee", IsActive = true };
        _userManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync(user);
        var result = await _service.RemoveRoleAsync(userId, "InvalidRole");
        Assert.True(result.IsFailure);
        Assert.Equal("Identity.InvalidRole", result.Error.Code);
        _userManager.Verify(x => x.RemoveFromRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }
    [Fact]
    public async Task RemoveRoleAsync_WhenUserDoesNotHaveRole_ShouldSucceed()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser { Id = userId, UserName = "employee", IsActive = true };

        _userManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync(user);
        _userManager.Setup(x => x.IsInRoleAsync(user, IdentityRoles.Employee)).ReturnsAsync(false);

        var result = await _service.RemoveRoleAsync(userId, IdentityRoles.Employee);

        Assert.True(result.IsSuccess);
        _userManager.Verify(x => x.RemoveFromRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }
    [Fact]
    public async Task DeactivateUserAsync_WhenTargetIsLastActiveAdmin_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "admin",
            IsActive = true
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Admin });
        _userQuery
            .Setup(x => x.CountActiveAdminsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var result = await _service.DeactivateUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.CannotDeactivateLastAdmin", result.Error.Code);

        _identityTransaction.Verify(
            x => x.BeginAsync(
                System.Data.IsolationLevel.Serializable,
                It.IsAny<CancellationToken>()),
            Times.Once);
        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Never);
        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
    }

    [Fact]
    public async Task DeactivateUserAsync_WhenAnotherActiveAdminExists_ShouldSucceed()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "admin-one",
            IsActive = true
        };
        var anotherAdmin = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "admin-two",
            IsActive = true
        };
        var tokens = new List<RefreshToken>
        {
            new() { UserId = userId, TokenHash = "token-1" }
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Admin });
        _userQuery
            .Setup(x => x.CountActiveAdminsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);
        _userManager
            .Setup(x => x.UpdateAsync(user))
            .ReturnsAsync(IdentityResult.Success);
        _refreshTokenStore
            .Setup(x => x.GetUnrevokedByUserIdAsync(
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(tokens);
        _refreshTokenStore
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(tokens.Count);

        var result = await _service.DeactivateUserAsync(userId);

        Assert.True(result.IsSuccess);
        Assert.False(user.IsActive);
        _identityTransaction.Verify(
            x => x.BeginAsync(
                System.Data.IsolationLevel.Serializable,
                It.IsAny<CancellationToken>()),
            Times.Once);
        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DeactivateUserAsync_ShouldDeactivateUserAndRevokeTokens()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "employee",
            IsActive = true
        };

        var tokens = new List<RefreshToken>
        {
            new() { UserId = userId, TokenHash = "token-1" },
            new() { UserId = userId, TokenHash = "token-2" }
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _refreshTokenStore
            .Setup(x => x.GetUnrevokedByUserIdAsync(
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(tokens);

        _userManager
            .Setup(x => x.UpdateAsync(user))
            .ReturnsAsync(IdentityResult.Success);

        _refreshTokenStore
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(tokens.Count);

        var result = await _service.DeactivateUserAsync(userId);

        Assert.True(result.IsSuccess);
        Assert.False(user.IsActive);
        Assert.Equal(new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc), user.UpdatedAtUtc);
        Assert.All(tokens, token => Assert.Equal(
            new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc),
            token.RevokedAtUtc));

        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);

        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }
    [Fact]
    public async Task DeactivateUserAsync_WhenUpdateFails_ShouldReturnFailure()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "employee",
            IsActive = true
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _refreshTokenStore
            .Setup(x => x.GetUnrevokedByUserIdAsync(
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<RefreshToken>());

        _userManager
            .Setup(x => x.UpdateAsync(user))
            .ReturnsAsync(IdentityResult.Failed(
                new IdentityError { Description = "Update failed." }));

        var result = await _service.DeactivateUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.UserDeactivationFailed", result.Error.Code);
        Assert.Contains("Update failed.", result.Error.Description);

        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);

        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }
    [Fact]
    public async Task DeactivateUserAsync_WhenUserDoesNotExist_ShouldFail()
    {
        var userId = Guid.NewGuid();

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync((ApplicationUser?)null);

        var result = await _service.DeactivateUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.UserNotFound", result.Error.Code);

        _identityTransaction.Verify(
            x => x.BeginAsync(
                It.IsAny<System.Data.IsolationLevel>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }
    [Fact]
    public async Task ActivateUserAsync_ShouldActivateUser()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "employee",
            IsActive = false
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _userManager
            .Setup(x => x.UpdateAsync(user))
            .ReturnsAsync(IdentityResult.Success);

        var result = await _service.ActivateUserAsync(userId);

        Assert.True(result.IsSuccess);
        Assert.True(user.IsActive);
        Assert.Equal(
            new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc),
            user.UpdatedAtUtc);
        Assert.NotNull(user.UpdatedBy);

        _userManager.Verify(x => x.UpdateAsync(user), Times.Once);
    }
    [Fact]
    public async Task ActivateUserAsync_WhenUpdateFails_ShouldReturnFailure()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "employee",
            IsActive = false
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _userManager
            .Setup(x => x.UpdateAsync(user))
            .ReturnsAsync(IdentityResult.Failed(
                new IdentityError { Description = "Activation failed." }));

        var result = await _service.ActivateUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.UserActivationFailed", result.Error.Code);
        Assert.Contains("Activation failed.", result.Error.Description);

        _userManager.Verify(x => x.UpdateAsync(user), Times.Once);
    }
    [Fact]
    public async Task ActivateUserAsync_WhenUserDoesNotExist_ShouldFail()
    {
        var userId = Guid.NewGuid();

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync((ApplicationUser?)null);

        var result = await _service.ActivateUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.UserNotFound", result.Error.Code);

        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);

    }
    [Fact]
    public async Task ArchiveUserAsync_WhenArchivingSelf_ShouldFail()
    {
        var userId = Guid.NewGuid();

        _currentUser
            .Setup(x => x.UserId)
            .Returns(userId);

        var result = await _service.ArchiveUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.CannotArchiveSelf", result.Error.Code);

        _userManager.Verify(
            x => x.FindByIdAsync(userId.ToString()),
            Times.Never);

        _identityTransaction.Verify(
            x => x.BeginAsync(
                It.IsAny<System.Data.IsolationLevel>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ArchiveUserAsync_WhenArchivingLastActiveAdmin_ShouldFail()
    {
        var userId = Guid.NewGuid();

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "admin",
            IsActive = true
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Admin });

        _userQuery
            .Setup(x => x.CountActiveAdminsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var result = await _service.ArchiveUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.CannotArchiveLastAdmin", result.Error.Code);

        _identityTransaction.Verify(
            x => x.BeginAsync(
                System.Data.IsolationLevel.Serializable,
                It.IsAny<CancellationToken>()),
            Times.Once);
        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Never);

        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
    }

    [Fact]
    public async Task ArchiveUserAsync_ShouldArchiveUserAndRevokeTokens()
    {
        var userId = Guid.NewGuid();

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "employee",
            IsActive = true,
            IsDeleted = false
        };

        var tokens = new List<RefreshToken>
        {
            new()
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                TokenHash = "token-hash-1",
                CreatedAtUtc = _clock.Object.UtcNow,
                ExpiresAtUtc = _clock.Object.UtcNow.AddDays(7)
            },
            new()
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                TokenHash = "token-hash-2",
                CreatedAtUtc = _clock.Object.UtcNow,
                ExpiresAtUtc = _clock.Object.UtcNow.AddDays(7)
            }
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });

        _userManager
            .Setup(x => x.UpdateAsync(user))
            .ReturnsAsync(IdentityResult.Success);

        _refreshTokenStore
            .Setup(x => x.GetUnrevokedByUserIdIncludingDeletedAsync(
                userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tokens);

        _refreshTokenStore
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);

        var result = await _service.ArchiveUserAsync(userId);

        Assert.True(result.IsSuccess);
        Assert.True(user.IsDeleted);
        Assert.False(user.IsActive);

        Assert.Equal(_clock.Object.UtcNow, user.DeletedAtUtc);
        Assert.Equal(_currentUser.Object.UserId?.ToString(), user.DeletedBy);
        Assert.Equal(_clock.Object.UtcNow, user.UpdatedAtUtc);
        Assert.Equal(_currentUser.Object.UserId?.ToString(), user.UpdatedBy);

        Assert.All(tokens, token =>
            Assert.Equal(_clock.Object.UtcNow, token.RevokedAtUtc));

        _userManager.Verify(x => x.UpdateAsync(user), Times.Once);

        _refreshTokenStore.Verify(
            x => x.GetUnrevokedByUserIdIncludingDeletedAsync(
                userId, It.IsAny<CancellationToken>()),
            Times.Once);

        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);

        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ArchiveUserAsync_WhenUpdateFails_ShouldReturnFailure()
    {
        var userId = Guid.NewGuid();

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "employee",
            IsActive = true
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });

        _userManager
            .Setup(x => x.UpdateAsync(user))
            .ReturnsAsync(IdentityResult.Failed(
                new IdentityError { Description = "Archive failed." }));

        var result = await _service.ArchiveUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.UserArchiveFailed", result.Error.Code);
        Assert.Contains("Archive failed.", result.Error.Description);

        _refreshTokenStore.Verify(
            x => x.GetUnrevokedByUserIdIncludingDeletedAsync(
                userId, It.IsAny<CancellationToken>()),
            Times.Never);

        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);

        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ArchiveUserAsync_WhenUserDoesNotExist_ShouldFail()
    {
        var userId = Guid.NewGuid();

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync((ApplicationUser?)null);

        var result = await _service.ArchiveUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.UserNotFound", result.Error.Code);

        _identityTransaction.Verify(
            x => x.BeginAsync(
                It.IsAny<System.Data.IsolationLevel>(),
                It.IsAny<CancellationToken>()),
            Times.Never);

        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
    }

    [Fact]
    public async Task RestoreUserAsync_WhenUserDoesNotExist_ShouldFail()
    {
        var userId = Guid.NewGuid();

        var userQuery = _userQuery;

        userQuery
            .Setup(x => x.FindIncludingDeletedAsync(
                userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ApplicationUser?)null);

        var result = await _service.RestoreUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.UserNotFound", result.Error.Code);

        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
    }

    [Fact]
    public async Task RestoreUserAsync_WhenUserIsNotArchived_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            IsDeleted = false
        };

        _userQuery
            .Setup(x => x.FindIncludingDeletedAsync(
                userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var result = await _service.RestoreUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.UserNotArchived", result.Error.Code);

        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
    }

    [Fact]
    public async Task RestoreUserAsync_ShouldRestoreUser()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            IsDeleted = true,
            IsActive = false,
            DeletedAtUtc = DateTime.UtcNow.AddDays(-2),
            DeletedBy = "previous-user"
        };

        _userQuery
            .Setup(x => x.FindIncludingDeletedAsync(
                userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _userManager
            .Setup(x => x.UpdateAsync(user))
            .ReturnsAsync(IdentityResult.Success);

        var result = await _service.RestoreUserAsync(userId);

        Assert.True(result.IsSuccess);
        Assert.False(user.IsDeleted);
        Assert.Null(user.DeletedAtUtc);
        Assert.Null(user.DeletedBy);
        Assert.True(user.IsActive);
        Assert.Equal(_clock.Object.UtcNow, user.UpdatedAtUtc);
        Assert.Equal(_currentUser.Object.UserId?.ToString(), user.UpdatedBy);

        _userManager.Verify(
            x => x.UpdateAsync(user),
            Times.Once);
    }

    [Fact]
    public async Task RestoreUserAsync_WhenUpdateFails_ShouldReturnFailure()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            IsDeleted = true,
            IsActive = false
        };

        _userQuery
            .Setup(x => x.FindIncludingDeletedAsync(
                userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _userManager
            .Setup(x => x.UpdateAsync(user))
            .ReturnsAsync(IdentityResult.Failed(
                new IdentityError { Description = "Restore failed" }));

        var result = await _service.RestoreUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.UserRestoreFailed", result.Error.Code);
        Assert.Contains("Restore failed", result.Error.Description);

        _userManager.Verify(
            x => x.UpdateAsync(user),
            Times.Once);
    }

    [Fact]
    public async Task UpdateUserAsync_WhenRemovingBranchFromEmployee_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "employee",
            BranchId = Guid.NewGuid()
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });

        var result = await _service.UpdateUserAsync(
            userId,
            new UpdateUserRequest("Employee", "employee@storex.test", null));

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchRequired", result.Error.Code);
        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
    }

    [Fact]
    public async Task UpdateUserAsync_WhenRemovingBranchFromAdmin_ShouldSucceed()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "admin",
            BranchId = Guid.NewGuid()
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Admin });
        _userManager
            .Setup(x => x.UpdateAsync(user))
            .ReturnsAsync(IdentityResult.Success);

        var result = await _service.UpdateUserAsync(
            userId,
            new UpdateUserRequest("Admin", "admin@storex.test", null));

        Assert.True(result.IsSuccess);
        Assert.Null(user.BranchId);
        _userManager.Verify(x => x.UpdateAsync(user), Times.Once);
    }

    [Fact]
    public async Task AssignRoleAsync_WhenAssigningEmployeeWithoutBranch_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "branchless"
        };
        var role = new ApplicationRole(IdentityRoles.Employee)
        {
            IsActive = true
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);
        _roleManager
            .Setup(x => x.FindByNameAsync(IdentityRoles.Employee))
            .ReturnsAsync(role);

        var result = await _service.AssignRoleAsync(userId, IdentityRoles.Employee);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchRequired", result.Error.Code);
        _userManager.Verify(
            x => x.AddToRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task AssignRoleAsync_WhenAssigningEmployeeToInactiveBranch_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "employee",
            BranchId = branchId
        };
        var role = new ApplicationRole(IdentityRoles.Employee)
        {
            IsActive = true
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);
        _roleManager
            .Setup(x => x.FindByNameAsync(IdentityRoles.Employee))
            .ReturnsAsync(role);
        _branchLookup
            .Setup(x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchLookupResponse(
                branchId, "BR01", "Inactive", false));

        var result = await _service.AssignRoleAsync(userId, IdentityRoles.Employee);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchInactive", result.Error.Code);
        _userManager.Verify(
            x => x.AddToRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
    }


    [Fact]
    public async Task ActivateUserAsync_WhenEmployeeHasNoBranch_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "employee",
            IsActive = false,
            BranchId = null
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });

        var result = await _service.ActivateUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchRequired", result.Error.Code);
        Assert.False(user.IsActive);
        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
    }

    [Fact]
    public async Task RestoreUserAsync_WhenEmployeeBranchNoLongerExists_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "employee",
            IsDeleted = true,
            IsActive = false,
            BranchId = branchId
        };

        _userQuery
            .Setup(x => x.FindIncludingDeletedAsync(
                userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });
        _branchLookup
            .Setup(x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((BranchLookupResponse?)null);

        var result = await _service.RestoreUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchNotFound", result.Error.Code);
        Assert.True(user.IsDeleted);
        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
    }

    [Fact]
    public async Task ActivateUserAsync_WhenEmployeeBranchIsInactive_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "inactive-branch-employee",
            IsActive = false,
            BranchId = branchId
        };

        _userManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });
        _branchLookup
            .Setup(x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchLookupResponse(
                branchId, "BR-INACTIVE", "Inactive Branch", false));

        var result = await _service.ActivateUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchInactive", result.Error.Code);
        Assert.False(user.IsActive);
        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
    }

    [Fact]
    public async Task RestoreUserAsync_WhenEmployeeBranchIsInactive_ShouldFail()
    {
        var userId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "archived-employee",
            IsDeleted = true,
            IsActive = false,
            BranchId = branchId
        };

        _userQuery
            .Setup(x => x.FindIncludingDeletedAsync(
                userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });
        _branchLookup
            .Setup(x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchLookupResponse(
                branchId, "BR-INACTIVE", "Inactive Branch", false));

        var result = await _service.RestoreUserAsync(userId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.BranchInactive", result.Error.Code);
        Assert.True(user.IsDeleted);
        _userManager.Verify(
            x => x.UpdateAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
    }


    [Fact]
    public async Task UpdateUserAsync_WhenBranchChanges_ShouldRevokeAllActiveRefreshTokens()
    {
        var userId = Guid.NewGuid();
        var oldBranchId = Guid.NewGuid();
        var newBranchId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "branch-change-user",
            DisplayName = "Before",
            Email = "before@storex.test",
            BranchId = oldBranchId
        };
        var tokens = new List<RefreshToken>
        {
            new() { UserId = userId, TokenHash = "hash-1" },
            new() { UserId = userId, TokenHash = "hash-2" }
        };

        _userManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync(user);
        _branchLookup.Setup(x => x.FindByIdAsync(newBranchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchLookupResponse(newBranchId, "BR02", "New Branch", true));
        _userManager.Setup(x => x.UpdateAsync(user)).ReturnsAsync(IdentityResult.Success);
        _refreshTokenStore.Setup(x => x.GetUnrevokedByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tokens);

        var result = await _service.UpdateUserAsync(
            userId,
            new UpdateUserRequest("After", "after@storex.test", newBranchId));

        Assert.True(result.IsSuccess);
        Assert.All(tokens, token => Assert.NotNull(token.RevokedAtUtc));
        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _transactionScope.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AssignRoleAsync_WhenRoleChanges_ShouldRevokeAllActiveRefreshTokens()
    {
        var userId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var user = new ApplicationUser { Id = userId, UserName = "role-user", BranchId = branchId };
        var tokens = new List<RefreshToken>
        {
            new() { UserId = userId, TokenHash = "role-hash" }
        };

        _userManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync(user);
        _roleManager.Setup(x => x.FindByNameAsync(IdentityRoles.Employee))
            .ReturnsAsync(new ApplicationRole(IdentityRoles.Employee) { IsActive = true });
        _userManager.Setup(x => x.IsInRoleAsync(user, IdentityRoles.Employee)).ReturnsAsync(false);
        _branchLookup.Setup(x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchLookupResponse(branchId, "BR01", "Branch", true));
        _userManager.Setup(x => x.AddToRoleAsync(user, IdentityRoles.Employee))
            .ReturnsAsync(IdentityResult.Success);
        _userManager.Setup(x => x.UpdateAsync(user)).ReturnsAsync(IdentityResult.Success);
        _refreshTokenStore.Setup(x => x.GetUnrevokedByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tokens);

        var result = await _service.AssignRoleAsync(userId, IdentityRoles.Employee);

        Assert.True(result.IsSuccess);
        Assert.All(tokens, token => Assert.NotNull(token.RevokedAtUtc));
        _refreshTokenStore.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _transactionScope.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RemoveRoleAsync_WhenRoleChanges_ShouldRevokeAllActiveRefreshTokens()
    {
        var userId = Guid.NewGuid();
        var user = new ApplicationUser { Id = userId, UserName = "role-user", IsActive = true };
        var tokens = new List<RefreshToken>
        {
            new() { UserId = userId, TokenHash = "role-hash" }
        };

        _userManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync(user);
        _userManager.Setup(x => x.IsInRoleAsync(user, IdentityRoles.Employee)).ReturnsAsync(true);
        _userManager.Setup(x => x.RemoveFromRoleAsync(user, IdentityRoles.Employee))
            .ReturnsAsync(IdentityResult.Success);
        _userManager.Setup(x => x.UpdateAsync(user)).ReturnsAsync(IdentityResult.Success);
        _refreshTokenStore.Setup(x => x.GetUnrevokedByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tokens);

        var result = await _service.RemoveRoleAsync(userId, IdentityRoles.Employee);

        Assert.True(result.IsSuccess);
        Assert.All(tokens, token => Assert.NotNull(token.RevokedAtUtc));
        _refreshTokenStore.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _transactionScope.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private Guid ActAsBranchEmployee()
    {
        var callerId = _currentUser.Object.UserId!.Value;
        var branchId = Guid.NewGuid();
        var caller = new ApplicationUser
        {
            Id = callerId,
            UserName = "branch-manager",
            BranchId = branchId,
            IsActive = true
        };

        _currentUser.Setup(x => x.BranchId).Returns(branchId);
        _userManager.Setup(x => x.FindByIdAsync(callerId.ToString()))
            .ReturnsAsync(caller);
        _userManager.Setup(x => x.GetRolesAsync(caller))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });

        return branchId;
    }

    [Fact]
    public async Task BranchScopedUser_CannotManageAdministratorAssignedToSameBranch()
    {
        var branchId = ActAsBranchEmployee();
        var adminId = Guid.NewGuid();
        var admin = new ApplicationUser
        {
            Id = adminId,
            UserName = "branch-admin",
            DisplayName = "Branch Admin",
            Email = "admin@storex.test",
            BranchId = branchId,
            IsActive = true
        };

        _userManager.Setup(x => x.FindByIdAsync(adminId.ToString())).ReturnsAsync(admin);
        _userManager.Setup(x => x.GetRolesAsync(admin))
            .ReturnsAsync(new List<string> { IdentityRoles.Admin });
        _userQuery.Setup(x => x.FindIncludingDeletedAsync(adminId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(admin);
        _userQuery.Setup(x => x.CountActiveAdminsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(5);

        var get = await _service.GetUserByIdAsync(adminId);
        var update = await _service.UpdateUserAsync(adminId,
            new UpdateUserRequest("Hijacked", "attacker@storex.test", branchId));
        var deactivate = await _service.DeactivateUserAsync(adminId);
        var activate = await _service.ActivateUserAsync(adminId);
        var archive = await _service.ArchiveUserAsync(adminId);
        var restore = await _service.RestoreUserAsync(adminId);
        var assignRole = await _service.AssignRoleAsync(adminId, IdentityRoles.Employee);
        var roles = await _service.GetUserRolesAsync(adminId);

        Assert.All(new[] { get.Error, update.Error, deactivate.Error, activate.Error,
                archive.Error, restore.Error, assignRole.Error },
            error => Assert.Equal("Identity.AdminAccountAccessDenied", error!.Code));
        Assert.Empty(roles);
        Assert.Equal("Branch Admin", admin.DisplayName);
        Assert.Equal("admin@storex.test", admin.Email);
        Assert.True(admin.IsActive);
        Assert.False(admin.IsDeleted);
        _userManager.Verify(x => x.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Never);
        _userManager.Verify(x => x.AddToRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task BranchScopedUser_CanStillManageEmployeeInSameBranch()
    {
        var branchId = ActAsBranchEmployee();
        var targetId = Guid.NewGuid();
        var target = new ApplicationUser
        {
            Id = targetId,
            UserName = "same-branch-employee",
            DisplayName = "Employee",
            Email = "employee@storex.test",
            BranchId = branchId,
            IsActive = true
        };

        _userManager.Setup(x => x.FindByIdAsync(targetId.ToString())).ReturnsAsync(target);
        _userManager.Setup(x => x.GetRolesAsync(target))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });

        var result = await _service.GetUserByIdAsync(targetId);

        Assert.True(result.IsSuccess);
        Assert.Equal(targetId, result.Value!.Id);
    }

    [Fact]
    public async Task DeactivateUserAsync_WhenTargetIsCurrentUser_ShouldFail()
    {
        var currentUserId = _currentUser.Object.UserId!.Value;

        var result = await _service.DeactivateUserAsync(currentUserId);

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.CannotDeactivateSelf", result.Error.Code);
        _userManager.Verify(x => x.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Never);
        _identityTransaction.Verify(x => x.BeginAsync(
            It.IsAny<System.Data.IsolationLevel>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AssignPermissionToRoleAsync_WhenCurrentUserIsNotAdmin_ShouldFail()
    {
        ActAsBranchEmployee();
        var result = await _service.AssignPermissionToRoleAsync(Guid.NewGuid(), Guid.NewGuid());

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.PermissionManagementDenied", result.Error.Code);
        _permissionStore.Verify(x => x.AddToRole(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
        _permissionStore.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RemovePermissionFromRoleAsync_WhenCurrentUserIsNotAdmin_ShouldFail()
    {
        ActAsBranchEmployee();
        var result = await _service.RemovePermissionFromRoleAsync(Guid.NewGuid(), Guid.NewGuid());

        Assert.True(result.IsFailure);
        Assert.Equal("Identity.PermissionManagementDenied", result.Error.Code);
        _permissionStore.Verify(x => x.RemoveFromRole(It.IsAny<RolePermission>()), Times.Never);
        _permissionStore.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

}
