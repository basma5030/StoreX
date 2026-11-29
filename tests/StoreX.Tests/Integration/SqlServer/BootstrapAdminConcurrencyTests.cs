using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.SqlClient;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Seeding;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Shared;
using StoreX.Tests.Infrastructure.SqlServer;

namespace StoreX.Tests.Integration.SqlServer;

[Collection(SqlServerTestCollection.Name)]
public sealed class BootstrapAdminConcurrencyTests
{
    private readonly SqlServerTestFixture _fixture;

    public BootstrapAdminConcurrencyTests(SqlServerTestFixture fixture)
    {
        _fixture = fixture;
    }

    [SqlServerFact]
    public async Task ConcurrentSeeders_ShouldCreateExactlyOneBootstrapAdmin()
    {
        var databaseName = $"StoreX_Bootstrap_{Guid.NewGuid():N}";
        var databaseConnection = new SqlConnectionStringBuilder(_fixture.ConnectionString)
        {
            InitialCatalog = databaseName
        };
        var masterConnection = new SqlConnectionStringBuilder(_fixture.ConnectionString)
        {
            InitialCatalog = "master"
        };

        await using (var connection = new SqlConnection(masterConnection.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE [{databaseName}];";
            await command.ExecuteNonQueryAsync();
        }

        try
        {
            using var firstFactory = new StoreXApiFactory(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:StoreX"] = databaseConnection.ConnectionString
                },
                useSqlServer: true);
            using var secondFactory = new StoreXApiFactory(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:StoreX"] = databaseConnection.ConnectionString
                },
                useSqlServer: true);

            // Initialize schema and startup seeders before racing the two bootstrap instances.
            _ = firstFactory.Services;
            _ = secondFactory.Services;

            await using var firstScope = firstFactory.Services.CreateAsyncScope();
            await using var secondScope = secondFactory.Services.CreateAsyncScope();

            var firstSeeder = CreateSeeder(firstScope.ServiceProvider);
            var secondSeeder = CreateSeeder(secondScope.ServiceProvider);

            await Task.WhenAll(
                firstSeeder.SeedAsync(),
                secondSeeder.SeedAsync());

            var dbContext = firstScope.ServiceProvider
                .GetRequiredService<StoreXDbContext>();
            var admins = await dbContext.Users
                .IgnoreQueryFilters()
                .Where(user => user.UserName == "parallel.bootstrap.admin")
                .ToListAsync();

            Assert.Single(admins);

            var userManager = firstScope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True(await userManager.IsInRoleAsync(admins[0], IdentityRoles.Admin));
        }
        finally
        {
            await using var connection = new SqlConnection(masterConnection.ConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText =
                $"IF DB_ID(N'{databaseName}') IS NOT NULL " +
                $"BEGIN ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                $"DROP DATABASE [{databaseName}]; END;";
            await command.ExecuteNonQueryAsync();
        }
    }

    private static BootstrapAdminSeeder CreateSeeder(IServiceProvider services)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Identity:BootstrapAdmin:UserName"] = "parallel.bootstrap.admin",
                ["Identity:BootstrapAdmin:Email"] = "parallel.bootstrap@storex.test",
                ["Identity:BootstrapAdmin:DisplayName"] = "Parallel Bootstrap Admin",
                ["Identity:BootstrapAdmin:Password"] = "StrongPassword123!"
            })
            .Build();

        return new BootstrapAdminSeeder(
            services.GetRequiredService<UserManager<ApplicationUser>>(),
            configuration,
            services.GetRequiredService<IClock>(),
            services.GetRequiredService<IIdentityTransaction>());
    }
}
