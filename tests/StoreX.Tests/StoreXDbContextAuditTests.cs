
using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Persistence.Auditing;
using StoreX.Api.Modules.Organization.Entities;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class StoreXDbContextAuditTests
{
    [Fact]
    public void SaveChanges_WhenAddingBranch_ShouldSetCreationAuditAndCreateAuditLog()
    {
        var userId = Guid.NewGuid();
        var clock = new TestClock(
            new DateTime(2026, 11, 12, 16, 0, 0, DateTimeKind.Utc));

        var currentUser = new TestCurrentUser(userId);

        using var context = CreateContext(clock, currentUser);

        var branch = new Branch("BR-001", "Main Branch", "Cairo");

        context.Branches.Add(branch);
        context.SaveChanges();

        Assert.Equal(clock.UtcNow, branch.CreatedAtUtc);
        Assert.Equal(userId.ToString(), branch.CreatedBy);
        Assert.Null(branch.UpdatedAtUtc);
        Assert.Null(branch.UpdatedBy);

        var auditLog = Assert.Single(context.AuditLogs);

        Assert.Equal(nameof(Branch), auditLog.EntityName);
        Assert.Equal(branch.Id, auditLog.EntityId);
        Assert.Equal("Added", auditLog.Action);
        Assert.Equal(userId, auditLog.UserId);
        Assert.Equal(clock.UtcNow, auditLog.ChangedAtUtc);
        Assert.Contains("Main Branch", auditLog.NewValues);
        Assert.Null(auditLog.OldValues);
    }

    [Fact]
    public void SaveChanges_WhenUpdatingBranch_ShouldSetUpdateAuditAndRecordChanges()
    {
        var firstUserId = Guid.NewGuid();
        var secondUserId = Guid.NewGuid();

        var clock = new TestClock(
            new DateTime(2026, 11, 12, 16, 0, 0, DateTimeKind.Utc));

        var currentUser = new TestCurrentUser(firstUserId);

        using var context = CreateContext(clock, currentUser);

        var branch = new Branch("BR-002", "Old Name", "Cairo");

        context.Branches.Add(branch);
        context.SaveChanges();

        var originalCreatedAt = branch.CreatedAtUtc;
        var originalCreatedBy = branch.CreatedBy;

        clock.UtcNow = clock.UtcNow.AddHours(1);
        currentUser.UserId = secondUserId;

        context.Entry(branch)
            .Property(x => x.Name)
            .CurrentValue = "New Name";

        context.SaveChanges();

        Assert.Equal(originalCreatedAt, branch.CreatedAtUtc);
        Assert.Equal(originalCreatedBy, branch.CreatedBy);

        Assert.Equal(clock.UtcNow, branch.UpdatedAtUtc);
        Assert.Equal(secondUserId.ToString(), branch.UpdatedBy);

        var auditLogs = context.AuditLogs
            .OrderBy(x => x.ChangedAtUtc)
            .ToList();

        Assert.Equal(2, auditLogs.Count);

        var updateLog = Assert.Single(
            auditLogs,
            x => x.Action == "Modified");

        Assert.Equal(branch.Id, updateLog.EntityId);
        Assert.Equal(secondUserId, updateLog.UserId);
        Assert.Contains("Old Name", updateLog.OldValues);
        Assert.Contains("New Name", updateLog.NewValues);
    }

    [Fact]
    public void SaveChanges_WhenDeletingBranch_ShouldSoftDeleteAndCreateAuditLog()
    {
        var userId = Guid.NewGuid();

        var clock = new TestClock(
            new DateTime(2026, 11, 12, 16, 0, 0, DateTimeKind.Utc));

        var currentUser = new TestCurrentUser(userId);

        using var context = CreateContext(clock, currentUser);

        var branch = new Branch("BR-003", "Deleted Branch", "Cairo");

        context.Branches.Add(branch);
        context.SaveChanges();

        clock.UtcNow = clock.UtcNow.AddHours(1);

        context.Branches.Remove(branch);
        context.SaveChanges();

        Assert.True(branch.IsDeleted);
        Assert.Equal(clock.UtcNow, branch.DeletedAtUtc);
        Assert.Equal(userId.ToString(), branch.DeletedBy);

        Assert.False(context.Branches.Any(x => x.Id == branch.Id));

        Assert.True(
            context.Branches
                .IgnoreQueryFilters()
                .Any(x => x.Id == branch.Id));

        var auditLogs = context.AuditLogs.ToList();

        Assert.Equal(2, auditLogs.Count);

        var deleteLog = Assert.Single(
            auditLogs,
            x => x.Action == "Deleted");

        Assert.Equal(branch.Id, deleteLog.EntityId);
        Assert.Equal(userId, deleteLog.UserId);
        Assert.Contains("IsDeleted", deleteLog.NewValues);
        Assert.Contains("DeletedAtUtc", deleteLog.NewValues);
    }

    [Fact]
    public async Task SaveChangesAsync_WhenAddingBranch_ShouldSetCreationAuditAndCreateAuditLog()
    {
        var userId = Guid.NewGuid();

        var clock = new TestClock(
            new DateTime(2026, 11, 12, 16, 0, 0, DateTimeKind.Utc));

        var currentUser = new TestCurrentUser(userId);

        await using var context = CreateContext(clock, currentUser);

        var branch = new Branch("BR-004", "Async Branch", "Cairo");

        context.Branches.Add(branch);

        await context.SaveChangesAsync();

        Assert.Equal(clock.UtcNow, branch.CreatedAtUtc);
        Assert.Equal(userId.ToString(), branch.CreatedBy);
        Assert.Null(branch.UpdatedAtUtc);
        Assert.Null(branch.UpdatedBy);

        var auditLog = Assert.Single(context.AuditLogs);

        Assert.Equal("Added", auditLog.Action);
        Assert.Equal(branch.Id, auditLog.EntityId);
        Assert.Equal(userId, auditLog.UserId);
    }

    [Fact]
    public void SaveChanges_WhenAddingRolePermission_ShouldCreateAuditLog()
    {
        var userId = Guid.NewGuid();
        var clock = new TestClock(
            new DateTime(2026, 11, 12, 16, 0, 0, DateTimeKind.Utc));
        var currentUser = new TestCurrentUser(userId);
        using var context = CreateContext(clock, currentUser);

        var role = new ApplicationRole("TestRole")
        {
            Id = Guid.NewGuid(),
            NormalizedName = "TESTROLE"
        };

        var permission = new Permission
        {
            Code = "Test.Permission",
            Description = "Test permission"
        };

        context.Set<ApplicationRole>().Add(role);
        context.Permissions.Add(permission);

        context.RolePermissions.Add(new RolePermission
        {
            RoleId = role.Id,
            Role = role,
            PermissionId = permission.Id,
            Permission = permission
        });

        context.SaveChanges();

        var auditLog = Assert.Single(
            context.AuditLogs,
            x => x.EntityName == nameof(RolePermission));

        Assert.Equal("Added", auditLog.Action);
        Assert.Equal(userId, auditLog.UserId);

        Assert.Null(auditLog.EntityId);
        Assert.NotNull(auditLog.EntityKey);

        using var keyDocument =
            System.Text.Json.JsonDocument.Parse(auditLog.EntityKey);

        Assert.Equal(
            role.Id,
            keyDocument.RootElement
                .GetProperty(nameof(RolePermission.RoleId))
                .GetGuid());

        Assert.Equal(
            permission.Id,
            keyDocument.RootElement
                .GetProperty(nameof(RolePermission.PermissionId))
                .GetGuid());
    }
    [Fact]
    public void SaveChanges_WhenAddingIdentityUserToken_ShouldNotAuditTokenValue()
    {
        var userId = Guid.NewGuid();
        var clock = new TestClock(
            new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc));
        var currentUser = new TestCurrentUser(userId);

        using var context = CreateContext(clock, currentUser);

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "audit-user",
            NormalizedUserName = "AUDIT-USER",
            DisplayName = "Audit User",
            Email = "audit@storex.test",
            NormalizedEmail = "AUDIT@STOREX.TEST"
        };

        context.Users.Add(user);
        context.SaveChanges();

        const string authenticatorSecret = "sensitive-authenticator-key";

        context.UserTokens.Add(new Microsoft.AspNetCore.Identity.IdentityUserToken<Guid>
        {
            UserId = userId,
            LoginProvider = "TestProvider",
            Name = "AuthenticatorKey",
            Value = authenticatorSecret
        });

        context.SaveChanges();

        var tokenAudit = Assert.Single(
            context.AuditLogs,
            log => log.EntityName.StartsWith(
                nameof(Microsoft.AspNetCore.Identity.IdentityUserToken<Guid>),
                StringComparison.Ordinal));

        Assert.DoesNotContain(authenticatorSecret, tokenAudit.NewValues);
        Assert.Null(tokenAudit.NewValues);
    }

    [Fact]
    public void SaveChanges_WhenAddingIdentityUserAndRefreshToken_ShouldRedactCredentialsFromAudit()
    {
        var userId = Guid.NewGuid();
        var clock = new TestClock(
            new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc));
        var currentUser = new TestCurrentUser(userId);

        using var context = CreateContext(clock, currentUser);

        const string passwordHash = "sensitive-password-hash";
        const string securityStamp = "sensitive-security-stamp";
        const string refreshTokenHash = "sensitive-refresh-token-hash";

        var user = new ApplicationUser
        {
            Id = userId,
            UserName = "redaction-user",
            NormalizedUserName = "REDACTION-USER",
            Email = "redaction@storex.test",
            NormalizedEmail = "REDACTION@STOREX.TEST",
            DisplayName = "Redaction User",
            PasswordHash = passwordHash,
            SecurityStamp = securityStamp
        };

        context.Users.Add(user);
        context.SaveChanges();

        context.RefreshTokens.Add(new RefreshToken
        {
            UserId = userId,
            User = user,
            TokenHash = refreshTokenHash,
            CreatedAtUtc = clock.UtcNow,
            ExpiresAtUtc = clock.UtcNow.AddDays(7)
        });
        context.SaveChanges();

        var userAudit = Assert.Single(
            context.AuditLogs,
            log => log.EntityName == nameof(ApplicationUser));
        var refreshTokenAudit = Assert.Single(
            context.AuditLogs,
            log => log.EntityName == nameof(RefreshToken));

        Assert.DoesNotContain(passwordHash, userAudit.NewValues ?? string.Empty);
        Assert.DoesNotContain(securityStamp, userAudit.NewValues ?? string.Empty);
        Assert.DoesNotContain(refreshTokenHash, refreshTokenAudit.NewValues ?? string.Empty);
        Assert.DoesNotContain("PasswordHash", userAudit.NewValues ?? string.Empty);
        Assert.DoesNotContain("SecurityStamp", userAudit.NewValues ?? string.Empty);
        Assert.DoesNotContain("TokenHash", refreshTokenAudit.NewValues ?? string.Empty);
    }

    [Fact]
    public void SaveChanges_WhenAddingEntityWithDatabaseGeneratedIntegerKey_ShouldAuditFinalKey()
    {
        var userId = Guid.NewGuid();
        var clock = new TestClock(
            new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc));
        var currentUser = new TestCurrentUser(userId);
        var interceptor = new AuditSaveChangesInterceptor(clock, currentUser);
        var options = new DbContextOptionsBuilder<GeneratedKeyTestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(interceptor)
            .Options;

        using var context = new GeneratedKeyTestDbContext(options);
        var entity = new GeneratedKeyEntity { Name = "Generated identity key" };

        context.Entities.Add(entity);
        context.SaveChanges();

        Assert.True(entity.Id > 0);

        var auditLog = Assert.Single(context.AuditLogs);
        Assert.Equal(nameof(GeneratedKeyEntity), auditLog.EntityName);
        Assert.Null(auditLog.EntityId);
        Assert.NotNull(auditLog.EntityKey);

        using var keyDocument = System.Text.Json.JsonDocument.Parse(auditLog.EntityKey);
        Assert.Equal(
            entity.Id,
            keyDocument.RootElement.GetProperty(nameof(GeneratedKeyEntity.Id)).GetInt32());
    }

    [Fact]
    public async Task SaveChangesAsync_WhenAddingEntityWithDatabaseGeneratedIntegerKey_ShouldAuditFinalKey()
    {
        var userId = Guid.NewGuid();
        var clock = new TestClock(
            new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc));
        var currentUser = new TestCurrentUser(userId);
        var interceptor = new AuditSaveChangesInterceptor(clock, currentUser);
        var options = new DbContextOptionsBuilder<GeneratedKeyTestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(interceptor)
            .Options;

        await using var context = new GeneratedKeyTestDbContext(options);
        var entity = new GeneratedKeyEntity { Name = "Async generated identity key" };

        context.Entities.Add(entity);
        await context.SaveChangesAsync();

        Assert.True(entity.Id > 0);

        var auditLog = Assert.Single(context.AuditLogs);
        Assert.Equal(nameof(GeneratedKeyEntity), auditLog.EntityName);
        Assert.NotNull(auditLog.EntityKey);

        using var keyDocument = System.Text.Json.JsonDocument.Parse(auditLog.EntityKey);
        Assert.Equal(
            entity.Id,
            keyDocument.RootElement.GetProperty(nameof(GeneratedKeyEntity.Id)).GetInt32());
    }

    private static StoreXDbContext CreateContext(
        TestClock clock,
        TestCurrentUser currentUser)
    {
        var interceptor = new AuditSaveChangesInterceptor(
            clock,
            currentUser);

        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(interceptor)
            .Options;

        return new StoreXDbContext(options);
    }

    private sealed class GeneratedKeyEntity
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class GeneratedKeyTestDbContext : DbContext
    {
        public GeneratedKeyTestDbContext(DbContextOptions<GeneratedKeyTestDbContext> options)
            : base(options)
        {
        }

        public DbSet<GeneratedKeyEntity> Entities => Set<GeneratedKeyEntity>();
        public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfiguration(new AuditLogConfiguration());
            modelBuilder.Entity<GeneratedKeyEntity>(entity =>
            {
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).ValueGeneratedOnAdd();
                entity.Property(x => x.Name).HasMaxLength(200);
            });
        }
    }

    private sealed class TestClock : IClock
    {
        public DateTime UtcNow { get; set; }

        public TestClock(DateTime utcNow)
        {
            UtcNow = utcNow;
        }
    }

    private sealed class TestCurrentUser : ICurrentUser
    {
        public Guid? UserId { get; set; }

        public Guid? BranchId => null;

        public TestCurrentUser(Guid? userId)
        {
            UserId = userId;
        }
    }
}
