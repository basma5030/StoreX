using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using StoreX.Api.Modules.Identity.Application;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Tests.Identity;

public class AuthenticationServiceTests
{
    private readonly Mock<UserManager<ApplicationUser>> _userManager;
    private readonly Mock<RoleManager<ApplicationRole>> _roleManager;
    private readonly Mock<IRefreshTokenStore> _refreshTokenStore;
    private readonly Mock<IIdentityTransaction> _identityTransaction;
    private readonly Mock<IIdentityTransactionScope> _transactionScope;
    private readonly Mock<IBranchLookup> _branchLookup;
    private readonly Mock<IClock> _clock;
    private readonly AuthenticationService _service;

    private readonly DateTime _now =
        new(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc);

    public AuthenticationServiceTests()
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
            .Setup(x => x.GetLockoutEnabledAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(true);
        _userManager
            .Setup(x => x.IsLockedOutAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(false);

        var roleStore = new Mock<IRoleStore<ApplicationRole>>();
        _roleManager = new Mock<RoleManager<ApplicationRole>>(
            roleStore.Object,
            Array.Empty<IRoleValidator<ApplicationRole>>(),
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            NullLogger<RoleManager<ApplicationRole>>.Instance);
        _roleManager
            .Setup(x => x.FindByNameAsync(It.IsAny<string>()))
            .ReturnsAsync((string roleName) => new ApplicationRole(roleName)
            {
                IsActive = true
            });

        _refreshTokenStore = new Mock<IRefreshTokenStore>();
        _refreshTokenStore
            .Setup(x => x.FindByHashForUpdateAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns((string hash, CancellationToken cancellationToken) =>
                _refreshTokenStore.Object.FindByHashAsync(hash, cancellationToken));
        _identityTransaction = new Mock<IIdentityTransaction>();
        _transactionScope = new Mock<IIdentityTransactionScope>();
        _branchLookup = new Mock<IBranchLookup>();
        _clock = new Mock<IClock>();

        _clock.Setup(x => x.UtcNow).Returns(_now);

        _userManager
            .Setup(x => x.GetRolesAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(new List<string> { IdentityRoles.Admin });

        _identityTransaction
            .Setup(x => x.BeginAsync(
                IsolationLevel.Serializable,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(_transactionScope.Object);

        _refreshTokenStore
            .Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SecretKey"] = "0123456789abcdef0123456789abcdef",
                ["Jwt:Issuer"] = "StoreX.Tests",
                ["Jwt:Audience"] = "StoreX.Tests",
                ["Jwt:ExpirationInMinutes"] = "60",
                ["Jwt:RefreshTokenExpirationInDays"] = "7"
            })
            .Build();

        _service = new AuthenticationService(
            _userManager.Object,
            _roleManager.Object,
            _clock.Object,
            configuration,
            _refreshTokenStore.Object,
            _identityTransaction.Object,
            _branchLookup.Object);
    }

    [Fact]
    public async Task LoginAsync_WhenSystemAdminHasInactiveAssignedBranch_ShouldSucceed()
    {
        var branchId = Guid.NewGuid();
        var user = CreateUser();
        user.BranchId = branchId;

        _userManager
            .Setup(x => x.FindByNameAsync("alice"))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.CheckPasswordAsync(user, "correct-password"))
            .ReturnsAsync(true);

        var result = await _service.LoginAsync(
            new LoginRequest("alice", "correct-password"));

        Assert.True(result.IsSuccess);
        _branchLookup.Verify(
            x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()),
            Times.Never);
        _refreshTokenStore.Verify(
            x => x.Add(It.IsAny<RefreshToken>()),
            Times.Once);
    }

    private static ApplicationUser CreateUser(
        bool isActive = true,
        bool isDeleted = false)
    {
        return new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "alice",
            Email = "alice@example.com",
            DisplayName = "Alice",
            IsActive = isActive,
            IsDeleted = isDeleted,
            SecurityStamp = Guid.NewGuid().ToString("N")
        };
    }

    private static string HashToken(string token)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToBase64String(hash);
    }

    [Fact]
    public async Task LoginAsync_WithValidCredentials_ShouldSucceed()
    {
        var user = CreateUser();

        _userManager
            .Setup(x => x.FindByNameAsync("alice"))
            .ReturnsAsync(user);

        _userManager
            .Setup(x => x.CheckPasswordAsync(user, "correct-password"))
            .ReturnsAsync(true);

        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Admin });

        RefreshToken? addedToken = null;

        _refreshTokenStore
            .Setup(x => x.Add(It.IsAny<RefreshToken>()))
            .Callback<RefreshToken>(token => addedToken = token);

        var result = await _service.LoginAsync(
            new LoginRequest("alice", "correct-password"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(user.Id, result.Value.UserId);
        Assert.Equal("Alice", result.Value.DisplayName);
        Assert.False(string.IsNullOrWhiteSpace(result.Value.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(result.Value.RefreshToken));

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(result.Value.AccessToken);
        Assert.Contains(
            jwt.Claims,
            claim => claim.Type == ClaimTypes.Role &&
                     claim.Value == IdentityRoles.Admin);
        Assert.Contains(
            jwt.Claims,
            claim => claim.Type == IdentityAuthorization.SecurityStampClaim &&
                     claim.Value == user.SecurityStamp);
        Assert.Equal(_now.AddMinutes(60), result.Value.AccessTokenExpiresAtUtc);

        Assert.NotNull(addedToken);
        Assert.Equal(user.Id, addedToken.UserId);
        Assert.Equal(_now, addedToken.CreatedAtUtc);
        Assert.Equal(_now.AddDays(7), addedToken.ExpiresAtUtc);

        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task LoginAsync_WhenUserHasInactiveRole_ShouldFail()
    {
        var user = CreateUser();

        _userManager
            .Setup(x => x.FindByNameAsync("alice"))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.CheckPasswordAsync(user, "correct-password"))
            .ReturnsAsync(true);
        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Admin });
        _roleManager
            .Setup(x => x.FindByNameAsync(IdentityRoles.Admin))
            .ReturnsAsync(new ApplicationRole(IdentityRoles.Admin)
            {
                IsActive = false
            });

        var result = await _service.LoginAsync(
            new LoginRequest("alice", "correct-password"));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidCredentials", result.Error.Code);
        _refreshTokenStore.Verify(
            x => x.Add(It.IsAny<RefreshToken>()),
            Times.Never);
    }

    [Fact]
    public async Task LoginAsync_WhenUserDoesNotExist_ShouldFail()
    {
        _userManager
            .Setup(x => x.FindByNameAsync("missing"))
            .ReturnsAsync((ApplicationUser?)null);

        var result = await _service.LoginAsync(
            new LoginRequest("missing", "password"));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidCredentials", result.Error.Code);

        _refreshTokenStore.Verify(
            x => x.Add(It.IsAny<RefreshToken>()),
            Times.Never);
    }

    [Fact]
    public async Task LoginAsync_WhenPasswordIsIncorrect_ShouldFail()
    {
        var user = CreateUser();

        _userManager
            .Setup(x => x.FindByNameAsync("alice"))
            .ReturnsAsync(user);

        _userManager
            .Setup(x => x.IsLockedOutAsync(user))
            .ReturnsAsync(false);

        _userManager
            .Setup(x => x.CheckPasswordAsync(user, "wrong-password"))
            .ReturnsAsync(false);

        var result = await _service.LoginAsync(
            new LoginRequest("alice", "wrong-password"));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidCredentials", result.Error.Code);

        _userManager.Verify(x => x.AccessFailedAsync(user), Times.Once);
        _userManager.Verify(
            x => x.ResetAccessFailedCountAsync(It.IsAny<ApplicationUser>()),
            Times.Never);
        _refreshTokenStore.Verify(
            x => x.Add(It.IsAny<RefreshToken>()),
            Times.Never);
    }

    [Fact]
    public async Task LoginAsync_WhenLegacyUserHasLockoutDisabled_ShouldEnableLockout()
    {
        var user = CreateUser();

        _userManager
            .Setup(x => x.FindByNameAsync("alice"))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.GetLockoutEnabledAsync(user))
            .ReturnsAsync(false);
        _userManager
            .Setup(x => x.SetLockoutEnabledAsync(user, true))
            .ReturnsAsync(IdentityResult.Success);
        _userManager
            .Setup(x => x.CheckPasswordAsync(user, "wrong-password"))
            .ReturnsAsync(false);

        var result = await _service.LoginAsync(
            new LoginRequest("alice", "wrong-password"));

        Assert.True(result.IsFailure);
        _userManager.Verify(x => x.SetLockoutEnabledAsync(user, true), Times.Once);
        _userManager.Verify(x => x.AccessFailedAsync(user), Times.Once);
    }

    [Fact]
    public async Task LoginAsync_WhenUserIsLockedOut_ShouldFailWithoutCheckingPassword()
    {
        var user = CreateUser();

        _userManager
            .Setup(x => x.FindByNameAsync("alice"))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.IsLockedOutAsync(user))
            .ReturnsAsync(true);

        var result = await _service.LoginAsync(
            new LoginRequest("alice", "correct-password"));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidCredentials", result.Error.Code);
        _userManager.Verify(
            x => x.CheckPasswordAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
        _userManager.Verify(x => x.AccessFailedAsync(It.IsAny<ApplicationUser>()), Times.Never);
        _refreshTokenStore.Verify(x => x.Add(It.IsAny<RefreshToken>()), Times.Never);
    }

    [Fact]
    public async Task LoginAsync_WithValidCredentials_ShouldResetFailedAccessCount()
    {
        var user = CreateUser();

        _userManager
            .Setup(x => x.FindByNameAsync("alice"))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.IsLockedOutAsync(user))
            .ReturnsAsync(false);
        _userManager
            .Setup(x => x.CheckPasswordAsync(user, "correct-password"))
            .ReturnsAsync(true);
        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Admin });

        var result = await _service.LoginAsync(
            new LoginRequest("alice", "correct-password"));

        Assert.True(result.IsSuccess);
        _userManager.Verify(x => x.ResetAccessFailedCountAsync(user), Times.Once);
    }

    [Fact]
    public async Task LoginAsync_WhenUserIsInactive_ShouldFail()
    {
        var user = CreateUser(isActive: false);

        _userManager
            .Setup(x => x.FindByNameAsync("alice"))
            .ReturnsAsync(user);

        var result = await _service.LoginAsync(
            new LoginRequest("alice", "password"));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidCredentials", result.Error.Code);

        _userManager.Verify(
            x => x.CheckPasswordAsync(
                It.IsAny<ApplicationUser>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task RefreshAsync_WithValidToken_ShouldRotateToken()
    {
        const string rawToken = "valid-refresh-token";
        var user = CreateUser();

        var storedToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = HashToken(rawToken),
            CreatedAtUtc = _now.AddDays(-1),
            ExpiresAtUtc = _now.AddDays(3)
        };

        _refreshTokenStore
            .Setup(x => x.FindByHashAsync(
                HashToken(rawToken),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(storedToken);

        _userManager
            .Setup(x => x.FindByIdAsync(user.Id.ToString()))
            .ReturnsAsync(user);

        RefreshToken? replacementToken = null;

        _refreshTokenStore
            .Setup(x => x.Add(It.IsAny<RefreshToken>()))
            .Callback<RefreshToken>(token => replacementToken = token);

        var result = await _service.RefreshAsync(
            new RefreshTokenRequest(rawToken));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.False(string.IsNullOrWhiteSpace(result.Value.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(result.Value.RefreshToken));

        Assert.NotNull(replacementToken);
        Assert.Equal(user.Id, replacementToken.UserId);

        Assert.Equal(_now, storedToken.RevokedAtUtc);
        Assert.Equal(replacementToken.Id, storedToken.ReplacedByTokenId);

        _identityTransaction.Verify(
            x => x.BeginAsync(
                IsolationLevel.Serializable,
                It.IsAny<CancellationToken>()),
            Times.Once);

        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);

        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RefreshAsync_WhenTokenDoesNotExist_ShouldFail()
    {
        const string rawToken = "unknown-token";

        _refreshTokenStore
            .Setup(x => x.FindByHashAsync(
                HashToken(rawToken),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((RefreshToken?)null);

        var result = await _service.RefreshAsync(
            new RefreshTokenRequest(rawToken));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidRefreshToken", result.Error.Code);

        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RefreshAsync_WhenTokenIsExpired_ShouldFail()
    {
        const string rawToken = "expired-token";

        var storedToken = new RefreshToken
        {
            UserId = Guid.NewGuid(),
            TokenHash = HashToken(rawToken),
            ExpiresAtUtc = _now.AddSeconds(-1)
        };

        _refreshTokenStore
            .Setup(x => x.FindByHashAsync(
                HashToken(rawToken),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(storedToken);

        var result = await _service.RefreshAsync(
            new RefreshTokenRequest(rawToken));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidRefreshToken", result.Error.Code);

        _userManager.Verify(
            x => x.FindByIdAsync(It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task RefreshAsync_WhenTokenIsReused_ShouldRevokeActiveTokens()
    {
        const string rawToken = "reused-token";
        var userId = Guid.NewGuid();

        var storedToken = new RefreshToken
        {
            UserId = userId,
            TokenHash = HashToken(rawToken),
            ExpiresAtUtc = _now.AddDays(3),
            RevokedAtUtc = _now.AddMinutes(-5),
            ReplacedByTokenId = Guid.NewGuid()
        };

        var activeTokens = new List<RefreshToken>
        {
            new()
            {
                UserId = userId,
                ExpiresAtUtc = _now.AddDays(3)
            },
            new()
            {
                UserId = userId,
                ExpiresAtUtc = _now.AddDays(5)
            }
        };

        _refreshTokenStore
            .Setup(x => x.FindByHashAsync(
                HashToken(rawToken),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(storedToken);

        _refreshTokenStore
            .Setup(x => x.GetUnrevokedByUserIdAsync(
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeTokens);

        var result = await _service.RefreshAsync(
            new RefreshTokenRequest(rawToken));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidRefreshToken", result.Error.Code);

        Assert.All(
            activeTokens,
            token => Assert.Equal(_now, token.RevokedAtUtc));

        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);

        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RefreshAsync_WhenUserIsInactive_ShouldRevokeTokenAndFail()
    {
        const string rawToken = "inactive-user-token";
        var user = CreateUser(isActive: false);

        var storedToken = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = HashToken(rawToken),
            ExpiresAtUtc = _now.AddDays(3)
        };

        _refreshTokenStore
            .Setup(x => x.FindByHashAsync(
                HashToken(rawToken),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(storedToken);

        _userManager
            .Setup(x => x.FindByIdAsync(user.Id.ToString()))
            .ReturnsAsync(user);

        var result = await _service.RefreshAsync(
            new RefreshTokenRequest(rawToken));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidRefreshToken", result.Error.Code);
        Assert.Equal(_now, storedToken.RevokedAtUtc);

        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);

        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RevokeAsync_WithActiveToken_ShouldRevokeToken()
    {
        const string rawToken = "active-token";

        var storedToken = new RefreshToken
        {
            UserId = Guid.NewGuid(),
            TokenHash = HashToken(rawToken),
            ExpiresAtUtc = _now.AddDays(3)
        };

        _refreshTokenStore
            .Setup(x => x.FindByHashAsync(
                HashToken(rawToken),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(storedToken);

        var result = await _service.RevokeAsync(
            new RevokeTokenRequest(rawToken));

        Assert.True(result.IsSuccess);
        Assert.Equal(_now, storedToken.RevokedAtUtc);

        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);

        _refreshTokenStore.Verify(
            x => x.FindByHashForUpdateAsync(
                HashToken(rawToken),
                It.IsAny<CancellationToken>()),
            Times.Once);

        _identityTransaction.Verify(
            x => x.BeginAsync(
                IsolationLevel.Serializable,
                It.IsAny<CancellationToken>()),
            Times.Once);

        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RevokeAsync_WhenTokenDoesNotExist_ShouldFail()
    {
        const string rawToken = "missing-token";

        _refreshTokenStore
            .Setup(x => x.FindByHashAsync(
                HashToken(rawToken),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((RefreshToken?)null);

        var result = await _service.RevokeAsync(
            new RevokeTokenRequest(rawToken));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidRefreshToken", result.Error.Code);

        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RevokeAsync_WhenTokenIsExpired_ShouldFail()
    {
        const string rawToken = "expired-token";

        var storedToken = new RefreshToken
        {
            UserId = Guid.NewGuid(),
            TokenHash = HashToken(rawToken),
            ExpiresAtUtc = _now.AddSeconds(-1)
        };

        _refreshTokenStore
            .Setup(x => x.FindByHashAsync(
                HashToken(rawToken),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(storedToken);

        var result = await _service.RevokeAsync(
            new RevokeTokenRequest(rawToken));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidRefreshToken", result.Error.Code);

        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task LoginAsync_WhenBranchlessEmployee_ShouldFail()
    {
        var user = CreateUser();

        _userManager
            .Setup(x => x.FindByNameAsync("alice"))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.CheckPasswordAsync(user, "correct-password"))
            .ReturnsAsync(true);
        _userManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string> { IdentityRoles.Employee });

        var result = await _service.LoginAsync(
            new LoginRequest("alice", "correct-password"));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidCredentials", result.Error.Code);
        _refreshTokenStore.Verify(
            x => x.Add(It.IsAny<RefreshToken>()),
            Times.Never);
    }

    [Fact]
    public async Task LoginAsync_WhenAssignedBranchIsInactive_ShouldFail()
    {
        _userManager
            .Setup(x => x.GetRolesAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(new List<string> { "BranchManager" });

        var branchId = Guid.NewGuid();
        var user = CreateUser();
        user.BranchId = branchId;

        _userManager
            .Setup(x => x.FindByNameAsync("alice"))
            .ReturnsAsync(user);
        _userManager
            .Setup(x => x.CheckPasswordAsync(user, "correct-password"))
            .ReturnsAsync(true);
        _branchLookup
            .Setup(x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchLookupResponse(
                branchId, "BR01", "Inactive Branch", false));

        var result = await _service.LoginAsync(
            new LoginRequest("alice", "correct-password"));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidCredentials", result.Error.Code);
        _refreshTokenStore.Verify(
            x => x.Add(It.IsAny<RefreshToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RefreshAsync_WhenAssignedBranchIsInactive_ShouldRevokeTokenAndFail()
    {
        _userManager
            .Setup(x => x.GetRolesAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(new List<string> { "BranchManager" });

        const string rawToken = "branch-inactive-refresh-token";
        var branchId = Guid.NewGuid();
        var user = CreateUser();
        user.BranchId = branchId;

        var storedToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = HashToken(rawToken),
            CreatedAtUtc = _now.AddDays(-1),
            ExpiresAtUtc = _now.AddDays(3)
        };

        _refreshTokenStore
            .Setup(x => x.FindByHashAsync(
                HashToken(rawToken),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(storedToken);
        _userManager
            .Setup(x => x.FindByIdAsync(user.Id.ToString()))
            .ReturnsAsync(user);
        _branchLookup
            .Setup(x => x.FindByIdAsync(branchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchLookupResponse(
                branchId, "BR01", "Inactive Branch", false));

        var result = await _service.RefreshAsync(
            new RefreshTokenRequest(rawToken));

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.InvalidRefreshToken", result.Error.Code);
        Assert.Equal(_now, storedToken.RevokedAtUtc);
        _refreshTokenStore.Verify(
            x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
            Times.Once);
        _transactionScope.Verify(
            x => x.CommitAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

}
