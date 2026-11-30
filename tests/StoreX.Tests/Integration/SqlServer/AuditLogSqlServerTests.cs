using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence.Auditing;
using StoreX.Api.Shared;
using StoreX.Tests.Infrastructure.SqlServer;

namespace StoreX.Tests.Integration.SqlServer;

[Collection(SqlServerTestCollection.Name)]
public sealed class AuditLogSqlServerTests
{
    private const string TableName = "AuditGeneratedKeyTestEntities";
    private readonly SqlServerTestFixture _fixture;

    public AuditLogSqlServerTests(SqlServerTestFixture fixture)
    {
        _fixture = fixture;
    }

    [SqlServerFact]
    public async Task SaveChanges_ShouldPersistAuditLogWithFinalSqlServerIdentityKey()
    {
        await using var context = CreateContext();
        await CreateTestTableAsync(context);

        try
        {
            var marker = $"SQL Server generated identity key {Guid.NewGuid():N}";
            var entity = new GeneratedKeyTestEntity
            {
                Name = marker
            };

            context.Entities.Add(entity);
            context.SaveChanges();

            Assert.True(entity.Id > 0);

            var auditLog = await context.AuditLogs
                .SingleAsync(x => x.EntityName == nameof(GeneratedKeyTestEntity) &&
                                   x.NewValues!.Contains(marker));

            Assert.Null(auditLog.EntityId);
            Assert.NotNull(auditLog.EntityKey);

            using var keyDocument = System.Text.Json.JsonDocument.Parse(auditLog.EntityKey);
            Assert.Equal(
                entity.Id,
                keyDocument.RootElement
                    .GetProperty(nameof(GeneratedKeyTestEntity.Id))
                    .GetInt32());

            Assert.Equal(1, await context.Entities.CountAsync());
        }
        finally
        {
            await DropTestTableAsync(context);
        }
    }

    [SqlServerFact]
    public async Task SaveChangesAsync_ShouldPersistAuditLogWithFinalSqlServerIdentityKey()
    {
        await using var context = CreateContext();
        await CreateTestTableAsync(context);

        try
        {
            var marker = $"SQL Server async generated identity key {Guid.NewGuid():N}";
            var entity = new GeneratedKeyTestEntity
            {
                Name = marker
            };

            context.Entities.Add(entity);
            await context.SaveChangesAsync();

            Assert.True(entity.Id > 0);

            var auditLog = await context.AuditLogs
                .SingleAsync(x => x.EntityName == nameof(GeneratedKeyTestEntity) &&
                                   x.NewValues!.Contains(marker));

            Assert.Null(auditLog.EntityId);
            Assert.NotNull(auditLog.EntityKey);

            using var keyDocument = System.Text.Json.JsonDocument.Parse(auditLog.EntityKey);
            Assert.Equal(
                entity.Id,
                keyDocument.RootElement
                    .GetProperty(nameof(GeneratedKeyTestEntity.Id))
                    .GetInt32());
        }
        finally
        {
            await DropTestTableAsync(context);
        }
    }

    [SqlServerFact]
    public async Task SaveChanges_WhenAuditInsertFailsInsideCallerTransaction_ShouldRollbackEntityChange()
    {
        await using var context = CreateContext();
        await CreateTestTableAsync(context);

        const string constraintName = "CK_AuditLogs_RejectGeneratedKeyTestEntity";

        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync();

            await context.Database.ExecuteSqlRawAsync(
                $"""
                 ALTER TABLE [audit].[AuditLogs] WITH NOCHECK
                 ADD CONSTRAINT [{constraintName}]
                 CHECK ([EntityName] <> '{nameof(GeneratedKeyTestEntity)}');
                 """);

            context.Entities.Add(new GeneratedKeyTestEntity
            {
                Name = "This write must roll back with its audit record"
            });

            await Assert.ThrowsAsync<DbUpdateException>(
                () => context.SaveChangesAsync());

            await using var verificationContext = CreateContext();
            Assert.Equal(0, await verificationContext.Entities.CountAsync());
        }
        finally
        {
            await using var cleanupContext = CreateContext();
            await cleanupContext.Database.ExecuteSqlRawAsync(
                $"""
                 IF OBJECT_ID(N'[audit].[{TableName}]', N'U') IS NOT NULL
                     DROP TABLE [audit].[{TableName}];

                 IF OBJECT_ID(N'[audit].[AuditLogs]', N'U') IS NOT NULL
                    AND EXISTS (
                        SELECT 1 FROM sys.check_constraints
                        WHERE name = N'{constraintName}')
                     ALTER TABLE [audit].[AuditLogs]
                     DROP CONSTRAINT [{constraintName}];
                 """);
        }
    }

    private StoreXAuditTestDbContext CreateContext()
    {
        var interceptor = new AuditSaveChangesInterceptor(
            new TestClock(),
            new TestCurrentUser());

        var options = new DbContextOptionsBuilder<StoreXAuditTestDbContext>()
            .UseSqlServer(_fixture.ConnectionString)
            .AddInterceptors(interceptor)
            .Options;

        return new StoreXAuditTestDbContext(options);
    }

    private static Task<int> CreateTestTableAsync(
        StoreXAuditTestDbContext context) =>
        context.Database.ExecuteSqlRawAsync(
            $"""
             IF OBJECT_ID(N'[audit].[{TableName}]', N'U') IS NOT NULL
                 DROP TABLE [audit].[{TableName}];

             CREATE TABLE [audit].[{TableName}]
             (
                 [Id] int IDENTITY(1,1) NOT NULL
                     CONSTRAINT [PK_{TableName}] PRIMARY KEY,
                 [Name] nvarchar(200) NOT NULL
             );
             """);

    private static Task<int> DropTestTableAsync(
        StoreXAuditTestDbContext context) =>
        context.Database.ExecuteSqlRawAsync(
            $"""
             IF OBJECT_ID(N'[audit].[{TableName}]', N'U') IS NOT NULL
                 DROP TABLE [audit].[{TableName}];
             """);

    private sealed class StoreXAuditTestDbContext : DbContext
    {
        public StoreXAuditTestDbContext(
            DbContextOptions<StoreXAuditTestDbContext> options)
            : base(options)
        {
        }

        public DbSet<GeneratedKeyTestEntity> Entities => Set<GeneratedKeyTestEntity>();
        public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<GeneratedKeyTestEntity>(entity =>
            {
                entity.ToTable(TableName, "audit");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).UseIdentityColumn();
                entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            });

            modelBuilder.ApplyConfiguration(new AuditLogConfiguration());
        }
    }

    private sealed class GeneratedKeyTestEntity
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class TestClock : IClock
    {
        public DateTime UtcNow { get; } = new(
            2026, 11, 28, 0, 0, 0, DateTimeKind.Utc);
    }

    private sealed class TestCurrentUser : ICurrentUser
    {
        public Guid? UserId { get; } = Guid.NewGuid();
        public Guid? BranchId => null;
    }
}
