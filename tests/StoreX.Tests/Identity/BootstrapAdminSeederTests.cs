using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Seeding;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Tests.Identity;

public sealed class BootstrapAdminSeederTests
{
    [Fact]
    public async Task Startup_WithBootstrapCredentials_ShouldCreateFirstAdmin()
    {
        var configuration = new Dictionary<string, string?>
        {
            ["Identity:BootstrapAdmin:UserName"] = "first.admin",
            ["Identity:BootstrapAdmin:Email"] = "admin@storex.test",
            ["Identity:BootstrapAdmin:DisplayName"] = "First Admin",
            ["Identity:BootstrapAdmin:Password"] = "StrongPassword123!"
        };

        await using var factory = new StoreXApiFactory(configuration);
        using var scope = factory.Services.CreateScope();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<ApplicationRole>>();

        var admin = await userManager.FindByNameAsync("first.admin");

        Assert.NotNull(admin);
        Assert.Equal("admin@storex.test", admin.Email);
        Assert.Equal("First Admin", admin.DisplayName);
        Assert.True(admin.IsActive);
        Assert.Equal("bootstrap", admin.CreatedBy);
        Assert.True(await userManager.IsInRoleAsync(admin, IdentityRoles.Admin));
        Assert.True(await roleManager.RoleExistsAsync(IdentityRoles.Admin));
    }

    [Fact]
    public async Task Startup_WithoutBootstrapCredentials_ShouldNotCreateAnyUser()
    {
        await using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<StoreXDbContext>();

        Assert.Empty(await dbContext.Users.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task SeedAsync_WhenCalledAgain_ShouldNotCreateDuplicateAdmin()
    {
        var configuration = new Dictionary<string, string?>
        {
            ["Identity:BootstrapAdmin:UserName"] = "first.admin",
            ["Identity:BootstrapAdmin:Email"] = "admin@storex.test",
            ["Identity:BootstrapAdmin:DisplayName"] = "First Admin",
            ["Identity:BootstrapAdmin:Password"] = "StrongPassword123!"
        };

        await using var factory = new StoreXApiFactory(configuration);
        using var scope = factory.Services.CreateScope();

        var seeder = scope.ServiceProvider
            .GetRequiredService<IEnumerable<IStoreXSeeder>>()
            .OfType<BootstrapAdminSeeder>()
            .Single();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<StoreXDbContext>();

        await seeder.SeedAsync();

        Assert.Equal(
            1,
            await dbContext.Users
                .IgnoreQueryFilters()
                .CountAsync(user => user.UserName == "first.admin"));
    }


    [Fact]
    public async Task SeedAsync_WhenARegularUserAlreadyExists_ShouldNotCreateBootstrapAdmin()
    {
        var configuration = new Dictionary<string, string?>
        {
            ["Identity:BootstrapAdmin:UserName"] = "first.admin",
            ["Identity:BootstrapAdmin:Email"] = "admin@storex.test",
            ["Identity:BootstrapAdmin:DisplayName"] = "First Admin",
            ["Identity:BootstrapAdmin:Password"] = "StrongPassword123!"
        };

        await using var factory = new StoreXApiFactory(configuration);
        using var scope = factory.Services.CreateScope();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        // The test host runs all startup seeders, including the bootstrap seeder.
        // Remove its first admin so we can simulate an already-provisioned regular account.
        var bootstrappedAdmin = await userManager.FindByNameAsync("first.admin");
        Assert.NotNull(bootstrappedAdmin);

        var deleteResult = await userManager.DeleteAsync(bootstrappedAdmin);
        Assert.True(deleteResult.Succeeded);

        var existingUser = new ApplicationUser
        {
            UserName = "existing.user",
            Email = "existing@storex.test",
            DisplayName = "Existing User",
            IsActive = true
        };

        var createResult = await userManager.CreateAsync(
            existingUser,
            "AnotherStrongPassword123!");

        Assert.True(createResult.Succeeded);

        var seeder = scope.ServiceProvider
            .GetRequiredService<IEnumerable<IStoreXSeeder>>()
            .OfType<BootstrapAdminSeeder>()
            .Single();

        await seeder.SeedAsync();

        Assert.Null(await userManager.FindByNameAsync("first.admin"));
        Assert.NotNull(await userManager.FindByNameAsync("existing.user"));
    }

    [Fact]
    public async Task Startup_WithIncompleteBootstrapCredentials_ShouldFailFast()
    {
        var configuration = new Dictionary<string, string?>
        {
            ["Identity:BootstrapAdmin:UserName"] = "first.admin",
            ["Identity:BootstrapAdmin:Email"] = "admin@storex.test"
        };

        await using var factory = new StoreXApiFactory(configuration);

        var exception = Assert.ThrowsAny<Exception>(() => _ = factory.Services);

        Assert.Contains(
            "Bootstrap admin configuration is incomplete",
            exception.ToString());
    }
}
