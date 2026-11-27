using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Shared;
using StoreX.Api.Infrastructure.Persistence;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using System.Data;


namespace StoreX.Api.Modules.Identity.Application;

public sealed class AuthenticationService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IClock _clock;
    private readonly IConfiguration _configuration;
    private readonly StoreXDbContext _dbContext;

    public AuthenticationService(
     UserManager<ApplicationUser> userManager,
     IClock clock,
     IConfiguration configuration,
     StoreXDbContext dbContext)
    {
        _userManager = userManager;
        _clock = clock;
        _configuration = configuration;
        _dbContext = dbContext;
    }
    public async Task<Result<ApplicationUser>> ValidateUserAsync(
    LoginRequest request)
    {
        var user = await _userManager.FindByNameAsync(request.UserName);

        if (user is null)
        {
            return Result<ApplicationUser>.Failure(
                new Error("Auth.InvalidCredentials", "Invalid username or password."));
        }

        if (!user.IsActive || user.IsDeleted)
        {
            return Result<ApplicationUser>.Failure(
                new Error("Auth.InvalidCredentials", "Invalid username or password."));
        }

        var isPasswordValid = await _userManager.CheckPasswordAsync(
            user,
            request.Password);

        if (!isPasswordValid)
        {
            return Result<ApplicationUser>.Failure(
                new Error("Auth.InvalidCredentials", "Invalid username or password."));
        }

        return Result<ApplicationUser>.Success(user);
    }
    private (string Token, DateTime ExpiresAtUtc) GenerateAccessToken(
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
        new(ClaimTypes.Email, user.Email ?? string.Empty)
    };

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

        await _dbContext.Set<RefreshToken>().AddAsync(tokenEntity);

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
        var tokenHash = HashRefreshToken(request.RefreshToken);

        await using var transaction =
            await _dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable);

        var storedToken = await _dbContext.Set<RefreshToken>()
            .FirstOrDefaultAsync(token => token.TokenHash == tokenHash);

        if (storedToken is null)
        {
            return Result<RefreshTokenResponse>.Failure(
                new Error("Auth.InvalidRefreshToken", "Invalid or expired refresh token."));
        }

        // Detect reuse of a rotated token.
        if (storedToken.RevokedAtUtc.HasValue)
        {
            if (storedToken.ReplacedByTokenId.HasValue)
            {
                var activeTokens = await _dbContext.Set<RefreshToken>()
                    .Where(token =>
                        token.UserId == storedToken.UserId &&
                        token.RevokedAtUtc == null)
                    .ToListAsync();

                foreach (var token in activeTokens)
                {
                    token.RevokedAtUtc = _clock.UtcNow;
                }

                await _dbContext.SaveChangesAsync();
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

        if (user is null || !user.IsActive)
        {
            storedToken.RevokedAtUtc = _clock.UtcNow;

            await _dbContext.SaveChangesAsync();
            await transaction.CommitAsync();

            return Result<RefreshTokenResponse>.Failure(
                new Error("Auth.InvalidRefreshToken", "Invalid or expired refresh token."));
        }

        var (accessToken, expiresAt) = GenerateAccessToken(user);

        var (newRefreshToken, replacementToken) =
            await CreateRefreshTokenAsync(user);

        storedToken.RevokedAtUtc = _clock.UtcNow;
        storedToken.ReplacedByTokenId = replacementToken.Id;

        await _dbContext.SaveChangesAsync();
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

        var (accessToken, expiresAt) = GenerateAccessToken(user);
        var (refreshToken, _) = await CreateRefreshTokenAsync(user);

        await _dbContext.SaveChangesAsync();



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
        var tokenHash = HashRefreshToken(request.RefreshToken);

        var storedToken = await _dbContext.Set<RefreshToken>()
            .FirstOrDefaultAsync(token => token.TokenHash == tokenHash);

        if (storedToken is null || !storedToken.IsActive)
        {
            return Result.Failure(
                new Error("Auth.InvalidRefreshToken", "Invalid or expired refresh token."));
        }

        storedToken.RevokedAtUtc = _clock.UtcNow;

        await _dbContext.SaveChangesAsync();

        return Result.Success();
    }

}
