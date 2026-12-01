using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreX.Tests.Infrastructure.SqlServer;
using Xunit;

namespace StoreX.Tests.Integration.SqlServer;

[Collection(SqlServerTestCollection.Name)]
public sealed class SqlServerMigrationsTests
{
    private readonly SqlServerTestFixture _fixture;

    public SqlServerMigrationsTests(SqlServerTestFixture fixture)
    {
        _fixture = fixture;
    }

    [SqlServerFact]
    public async Task Database_Should_Have_All_Expected_Migrations()
    {
        await using var scope = _fixture.CreateScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<StoreX.Api.Infrastructure.Persistence.StoreXDbContext>();

        var appliedMigrations =
            await dbContext.Database.GetAppliedMigrationsAsync();

        var expectedMigrations = new[]
        {
            "20261112165445_InitialCreate",
            "20261112205810_AddAuditLogs",
            "20261121150214_AddIdentity",
            "20261122123824_AddRefreshTokenReplacementRelation",
            "20261127224541_AddCatalogTables",
            "20261128005342_AddCatalogPrices",
            "20261128012741_AddCatalogPriceProposals",
            "20261128021609_AddAuditEntityKey",
            "20261128070539_AddAccountingPartiesTreasury",
            "20261128162000_AddIdentityBranchForeignKeyAndRefreshTokenLookupIndex",
            "20261129033505_RemoveCategoryAndUnitActiveStatus",
            "20261129100000_EnforceSingleOpenPricePerItem",
            "20261129153952_RemoveItemActiveStatus",
            "20261129190000_CaptureExpectedPriceForProposal"
        };

        Assert.Equal(expectedMigrations, appliedMigrations);
    }
}
