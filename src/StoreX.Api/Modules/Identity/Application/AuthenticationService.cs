using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Identity.Application;

public sealed class AuthenticationService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly IClock _clock;
    private readonly IConfiguration _configuration;
    private readonly IRefreshTokenStore _refreshTokenStore;
    private readonly IIdentityTransaction _identityTransaction;
    private readonly IBranchLookup _branchLookup;

    public AuthenticationService(
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        IClock clock,
        IConfiguration configuration,
        IRefreshTokenStore refreshTokenStore,
        IIdentityTransaction identityTransaction,
        IBranchLookup branchLookup)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _clock = clock;
        _configuration = configuration;
        _refreshTokenStore = refreshTokenStore;
        _identityTransaction = identityTransaction;
        _branchLookup = branchLookup;
    }

    public async Task<Result<ApplicationUser>> ValidateUserAsync(
        LoginRequest request)
    {
        if (request is null ||
            string.IsNullOrWhiteSpace(request.UserName) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return Result<ApplicationUser>.Failure(
                new Error("Auth.InvalidCredentials", "Invalid username or password."));
        }

        var user = await _userManager.FindByNameAsync(request.UserName.Trim());

        if (user is null || !user.IsActive || user.IsDeleted)
        {
            return Result<ApplicationUser>.Failure(
                new Error("Auth.InvalidCredentials", "Invalid username or password."));
        }

        // LockoutEnabled is persisted per user. Enable it for accounts created
        // before the lockout policy was introduced, not only for new accounts.
        if (!await _userManager.GetLockoutEnabledAsync(user))
        {
            var lockoutResult = await _userManager.SetLockoutEnabledAsync(user, true);
            if (!lockoutResult.Succeeded)
            {
                return Result<ApplicationUser>.Failure(
                    new Error("Auth.InvalidCredentials", "Invalid username or password."));
            }
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            return Result<ApplicationUser>.Failure(
                new Error("Auth.InvalidCredentials", "Invalid username or password."));
        }

        var isPasswordValid = await _userManager.CheckPasswordAsync(
            user,
            request.Password);

        if (!isPasswordValid)
        {
            await _userManager.AccessFailedAsync(user);

            return Result<ApplicationUser>.Failure(
                new Error("Auth.InvalidCredentials", "Invalid username or password."));
        }

        if (!await HasValidBranchAssignmentAsync(user))
        {
            return Result<ApplicationUser>.Failure(
                new Error("Auth.InvalidCredentials", "Invalid username or password."));
        }

        await _userManager.ResetAccessFailedCountAsync(user);

        return Result<ApplicationUser>.Success(user);
    }

    private async Task<bool> HasValidBranchAssignmentAsync(
        ApplicationUser user)
    {
        var roles = await _userManager.GetRolesAsync(user);

        if (roles.Count == 0)
            return false;

        foreach (var roleName in roles)
        {
            var role = await _roleManager.FindByNameAsync(roleName);
            if (role is null || !role.IsActive)
                return false;
        }

        // Admin is a system-wide role, even if it also has another role assigned.
        var isSystemAdmin = roles.Contains(
            IdentityRoles.Admin,
            StringComparer.OrdinalIgnoreCase);

        if (!isSystemAdmin && user.BranchId is null)
            return false;

        // A system administrator is global and is not constrained by branch state.
        if (isSystemAdmin)
            return true;

        if (user.BranchId is null)
            return true;

        var branch = await _branchLookup.FindByIdAsync(user.BranchId.Value);

        return branch is { IsActive: true };
    }

    private async Task<(string Token, DateTime ExpiresAtUtc)> GenerateAccessTokenAsync(
        ApplicationUser user)
    {
        var jwtSettings = _configuration.GetSection("Jwt");

        var secretKey = jwtSettings["SecretKey"]
            ?? throw new InvalidOperationException("JWT SecretKey is missing.");

        var issuer = jwtSettings["Issuer"];
        var audience = jwtSettings["Audience"];

        var expirationInMinutes = int.Parse(
            jwtSettings["ExpirationInMinutes"] ?? "60");

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Email, user.Email ?? string.Empty),
            new(IdentityAuthorization.SecurityStampClaim, user.SecurityStamp ?? string.Empty)
        };

        var roles = await _userManager.GetRolesAsync(user);
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        if (user.BranchId.HasValue)
        {
            claims.Add(new Claim("BranchId", user.BranchId.Value.ToString()));
        }

        var key = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(secretKey));

        var credentials = new SigningCredentials(
            key,
            SecurityAlgorithms.HmacSha256);

        var expiresAt = _clock.UtcNow.AddMinutes(expirationInMinutes);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials);

        return (
            new JwtSecurityTokenHandler().WriteToken(token),
            expiresAt);
    }

    private async Task<(string Token, RefreshToken Entity)>
        CreateRefreshTokenAsync(ApplicationUser user)
    {
        var randomBytes = RandomNumberGenerator.GetBytes(64);
        var refreshToken = Convert.ToBase64String(randomBytes);
        var tokenHash = HashRefreshToken(refreshToken);

        var expirationInDays = int.Parse(
            _configuration["Jwt:RefreshTokenExpirationInDays"] ?? "7");

        var tokenEntity = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = tokenHash,
            CreatedAtUtc = _clock.UtcNow,
            ExpiresAtUtc = _clock.UtcNow.AddDays(expirationInDays)
        };

        _refreshTokenStore.Add(tokenEntity);

        return (refreshToken, tokenEntity);
    }

    private static string HashRefreshToken(string refreshToken)
    {
        var hash = SHA256.HashData(
            Encoding.UTF8.GetBytes(refreshToken));

        return Convert.ToBase64String(hash);
    }

    public async Task<Result<RefreshTokenResponse>> RefreshAsync(
        RefreshTokenRequest request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return Result<RefreshTokenResponse>.Failure(
                new Error("Auth.InvalidRefreshToken", "Invalid or expired refresh token."));
        }

        var tokenHash = HashRefreshToken(request.RefreshToken);

        await using var transaction =
            await _identityTransaction.BeginAsync(
                IsolationLevel.Serializable);

        var storedToken = await _refreshTokenStore.FindByHashForUpdateAsync(tokenHash);

        if (storedToken is null)
        {
            return Result<RefreshTokenResponse>.Failure(
                new Error("Auth.InvalidRefreshToken", "Invalid or expired refresh token."));
        }

        if (storedToken.RevokedAtUtc.HasValue)
        {
            if (storedToken.ReplacedByTokenId.HasValue)
            {
                var activeTokens =
                    await _refreshTokenStore.GetUnrevokedByUserIdAsync(
                        storedToken.UserId);

                foreach (var token in activeTokens)
                {
                    token.RevokedAtUtc = _clock.UtcNow;
                }

                await _refreshTokenStore.SaveChangesAsync();
                await transaction.CommitAsync();
            }

            return Result<RefreshTokenResponse>.Failure(
                new Error("Auth.InvalidRefreshToken", "Invalid or expired refresh token."));
        }

        if (storedToken.ExpiresAtUtc <= _clock.UtcNow)
        {
            return Result<RefreshTokenResponse>.Failure(
                new Error("Auth.InvalidRefreshToken", "Invalid or expired refresh token."));
        }

        var user = await _userManager.FindByIdAsync(
            storedToken.UserId.ToString());

        if (user is null ||
            !user.IsActive ||
            user.IsDeleted ||
            !await HasValidBranchAssignmentAsync(user))
        {
            storedToken.RevokedAtUtc = _clock.UtcNow;

            await _refreshTokenStore.SaveChangesAsync();
            await transaction.CommitAsync();

            return Result<RefreshTokenResponse>.Failure(
                new Error("Auth.InvalidRefreshToken", "Invalid or expired refresh token."));
        }

        var (accessToken, expiresAt) = await GenerateAccessTokenAsync(user);

        var (newRefreshToken, replacementToken) =
            await CreateRefreshTokenAsync(user);

        storedToken.RevokedAtUtc = _clock.UtcNow;
        storedToken.ReplacedByTokenId = replacementToken.Id;

        await _refreshTokenStore.SaveChangesAsync();
        await transaction.CommitAsync();

        return Result<RefreshTokenResponse>.Success(
            new RefreshTokenResponse(
                accessToken,
                newRefreshToken,
                expiresAt));
    }

    public async Task<Result<LoginResponse>> LoginAsync(
        LoginRequest request)
    {
        var validationResult = await ValidateUserAsync(request);

        if (validationResult.IsFailure)
        {
            return Result<LoginResponse>.Failure(validationResult.Error);
        }

        var user = validationResult.Value!;

        var (accessToken, expiresAt) = await GenerateAccessTokenAsync(user);
        var (refreshToken, _) = await CreateRefreshTokenAsync(user);

        await _refreshTokenStore.SaveChangesAsync();

        return Result<LoginResponse>.Success(
            new LoginResponse(
                user.Id,
                user.DisplayName,
                accessToken,
                refreshToken,
                expiresAt));
    }

    public async Task<Result> RevokeAsync(
        RevokeTokenRequest request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return Result.Failure(
                new Error("Auth.InvalidRefreshToken", "Invalid or expired refresh token."));
        }

        var tokenHash = HashRefreshToken(request.RefreshToken);

        await using var transaction = await _identityTransaction.BeginAsync(
            IsolationLevel.Serializable);

        var storedToken = await _refreshTokenStore.FindByHashForUpdateAsync(tokenHash);

        if (storedToken is null ||
            storedToken.RevokedAtUtc.HasValue ||
            storedToken.ExpiresAtUtc <= _clock.UtcNow)
        {
            return Result.Failure(
                new Error("Auth.InvalidRefreshToken", "Invalid or expired refresh token."));
        }

        storedToken.RevokedAtUtc = _clock.UtcNow;

        await _refreshTokenStore.SaveChangesAsync();
        await transaction.CommitAsync();

        return Result.Success();
    }
}
