
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Api.Infrastructure;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Persistence.Auditing;
using StoreX.Api.Shared;

namespace StoreX.Tests.Infrastructure.SqlServer;

public sealed class SqlServerTestFixture : IAsyncLifetime
{
    private const string ExpectedDatabaseName = "StoreX_IntegrationTests";

    private readonly string? _connectionString =
        Environment.GetEnvironmentVariable("STOREX_SQLSERVER_TEST_CONNECTION");

    private string? _testConnectionString;
    private string? _testDatabaseName;
    private ServiceProvider? _serviceProvider;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_connectionString);

    public string ConnectionString => _testConnectionString
        ?? throw new InvalidOperationException(
            "SQL Server integration tests are not configured.");

    public AsyncServiceScope CreateScope()
    {
        return _serviceProvider?.CreateAsyncScope()
            ?? throw new InvalidOperationException(
                "SQL Server fixture has not been initialized.");
    }

    public async Task InitializeAsync()
    {
        if (!IsConfigured)
            return;

        var connectionStringBuilder =
            new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(_connectionString);

        if (!string.Equals(
                connectionStringBuilder.InitialCatalog,
                ExpectedDatabaseName,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"SQL Server integration tests must use '{ExpectedDatabaseName}'.");
        }

        // Use a fresh database for every fixture instance. This prevents stale
        // migration-history rows from a previous local run affecting this test run,
        // while preserving the user's existing StoreX_IntegrationTests database.
        _testDatabaseName = $"{ExpectedDatabaseName}_{Guid.NewGuid():N}";

        var testConnectionStringBuilder =
            new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(_connectionString)
            {
                InitialCatalog = _testDatabaseName,
                MultipleActiveResultSets = false
            };
        _testConnectionString = testConnectionStringBuilder.ConnectionString;

        var masterConnectionStringBuilder =
            new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(_testConnectionString)
            {
                InitialCatalog = "master"
            };

        await using (var masterConnection = new Microsoft.Data.SqlClient.SqlConnection(
            masterConnectionStringBuilder.ConnectionString))
        {
            await masterConnection.OpenAsync();

            await using var command = masterConnection.CreateCommand();
            command.CommandText = $"CREATE DATABASE [{_testDatabaseName}];";

            await command.ExecuteNonQueryAsync();
        }

        var services = new ServiceCollection();

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<AuditSaveChangesInterceptor>();

        services.AddDbContext<StoreXDbContext>((serviceProvider, options) =>
        {
            options.UseSqlServer(_testConnectionString);

            options.AddInterceptors(
                serviceProvider.GetRequiredService<AuditSaveChangesInterceptor>());
        });

        _serviceProvider = services.BuildServiceProvider();

        await using var scope = _serviceProvider.CreateAsyncScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<StoreXDbContext>();

        await dbContext.Database.MigrateAsync();

        var appliedMigrations =
            await dbContext.Database.GetAppliedMigrationsAsync();

        var expectedMigrations = new[]
        {
            "20261112165445_InitialCreate",
            "20261112205810_AddAuditLogs",
            "20261121150214_AddIdentity",
            "20261122123824_AddRefreshTokenReplacementRelation",
            "20261128021609_AddAuditEntityKey",
            "20261128162000_AddIdentityBranchForeignKeyAndRefreshTokenLookupIndex",
            "20261127224541_AddCatalogTables",
            "20261128005342_AddCatalogPrices",
            "20261128012741_AddCatalogPriceProposals",
            "20261129033505_RemoveCategoryAndUnitActiveStatus",
            "20261129100000_EnforceSingleOpenPricePerItem",
            "20261129153952_RemoveItemActiveStatus",
            "20261129190000_CaptureExpectedPriceForProposal"
        };

        var missingMigrations = expectedMigrations
            .Except(appliedMigrations, StringComparer.Ordinal)
            .ToArray();

        if (missingMigrations.Length > 0)
        {
            throw new InvalidOperationException(
                $"Missing SQL Server migrations: {string.Join(", ", missingMigrations)}");
        }
    }

    public async Task DisposeAsync()
    {
        if (_serviceProvider is not null)
            await _serviceProvider.DisposeAsync();

        if (_testDatabaseName is null || string.IsNullOrWhiteSpace(_connectionString))
            return;

        var masterConnectionStringBuilder =
            new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(_connectionString)
            {
                InitialCatalog = "master"
            };

        await using var masterConnection = new Microsoft.Data.SqlClient.SqlConnection(
            masterConnectionStringBuilder.ConnectionString);
        await masterConnection.OpenAsync();

        await using var command = masterConnection.CreateCommand();
        command.CommandText = $@"
IF DB_ID(N'{_testDatabaseName}') IS NOT NULL
BEGIN
    ALTER DATABASE [{_testDatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [{_testDatabaseName}];
END;";
        await command.ExecuteNonQueryAsync();
    }
}
