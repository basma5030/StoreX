using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Tests.Identity;

public sealed class IdentityPermissionSeederIntegrationTests
{
    [Fact]
    public async Task ApplicationStartup_ShouldSeedEmployeeRoleAndAllowAssignment()
    {
        using var factory = new StoreXApiFactory();
        using var scope = factory.Services.CreateScope();

        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<ApplicationRole>>();
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        var employeeRole = await roleManager.FindByNameAsync(IdentityRoles.Employee);
        Assert.NotNull(employeeRole);
        Assert.True(employeeRole.IsActive);

        var user = new ApplicationUser
        {
            UserName = $"employee-{Guid.NewGuid():N}",
            Email = "employee@storex.test",
            DisplayName = "Test Employee",
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        var createResult = await userManager.CreateAsync(user);
        Assert.True(createResult.Succeeded,
            string.Join("; ", createResult.Errors.Select(error => error.Description)));

        var assignResult = await userManager.AddToRoleAsync(user, IdentityRoles.Employee);
        Assert.True(assignResult.Succeeded,
            string.Join("; ", assignResult.Errors.Select(error => error.Description)));

        Assert.Contains(
            IdentityRoles.Employee,
            await userManager.GetRolesAsync(user));
    }
}
