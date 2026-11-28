using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Shared;

namespace StoreX.Api.Infrastructure.Seeding;

/// <summary>
/// Creates the first administrator only when no account exists and explicit
/// bootstrap credentials have been supplied through configuration.
/// </summary>
public sealed class BootstrapAdminSeeder : IStoreXSeeder
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IConfiguration _configuration;
    private readonly IClock _clock;
    private readonly IIdentityTransaction _identityTransaction;

    public BootstrapAdminSeeder(
        UserManager<ApplicationUser> userManager,
        IConfiguration configuration,
        IClock clock,
        IIdentityTransaction identityTransaction)
    {
        _userManager = userManager;
        _configuration = configuration;
        _clock = clock;
        _identityTransaction = identityTransaction;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var settings = _configuration.GetSection("Identity:BootstrapAdmin");
        var userName = settings["UserName"];
        var email = settings["Email"];
        var displayName = settings["DisplayName"];
        var password = settings["Password"];

        var values = new[] { userName, email, displayName, password };
        if (values.All(string.IsNullOrWhiteSpace))
            return;

        if (values.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException(
                "Bootstrap admin configuration is incomplete. Configure UserName, Email, DisplayName, and Password.");
        }

        // Serialize first-admin provisioning across concurrent application startups.
        await using var transaction = await _identityTransaction.BeginAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        await _identityTransaction.AcquireApplicationLockAsync(
            "StoreX:BootstrapAdmin",
            cancellationToken);

        var hasAnyUser = await _userManager.Users
            .IgnoreQueryFilters()
            .AnyAsync(cancellationToken);

        if (hasAnyUser)
            return;

        var admin = new ApplicationUser
        {
            UserName = userName,
            Email = email,
            EmailConfirmed = true,
            DisplayName = displayName!,
            IsActive = true,
            CreatedAtUtc = _clock.UtcNow,
            CreatedBy = "bootstrap"
        };

        var createResult = await _userManager.CreateAsync(admin, password!);
        if (!createResult.Succeeded)
        {
            var errors = string.Join(
                "; ",
                createResult.Errors.Select(error => error.Description));

            throw new InvalidOperationException(
                $"Failed to create bootstrap administrator: {errors}");
        }

        var roleResult = await _userManager.AddToRoleAsync(admin, IdentityRoles.Admin);
        if (!roleResult.Succeeded)
        {
            var errors = string.Join(
                "; ",
                roleResult.Errors.Select(error => error.Description));

            throw new InvalidOperationException(
                $"Failed to assign the Admin role to the bootstrap administrator: {errors}");
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
