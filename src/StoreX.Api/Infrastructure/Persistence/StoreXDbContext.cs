

using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

using StoreX.Api.Infrastructure.Persistence.Auditing;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Modules.Organization.Entities;
using StoreX.Api.Shared;
using StoreX.Api.Modules.Catalog.Domain;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Modules.Parties.Domain;
using StoreX.Api.Modules.Treasury.Domain;
namespace StoreX.Api.Infrastructure.Persistence;

public sealed class StoreXDbContext
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>
{
    public StoreXDbContext(
        DbContextOptions<StoreXDbContext> options)
        : base(options)
    {
    }

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Unit> Units => Set<Unit>();

    public DbSet<Item> Items => Set<Item>();

    public DbSet<Price> Prices => Set<Price>();

    public DbSet<PriceProposal> PriceProposals => Set<PriceProposal>();

    public DbSet<PriceProposalLine> PriceProposalLines => Set<PriceProposalLine>();

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<AccountingPeriod> AccountingPeriods => Set<AccountingPeriod>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<CashTransfer> CashTransfers => Set<CashTransfer>();
    public DbSet<Cashbox> Cashboxes => Set<Cashbox>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Identity tables
        modelBuilder.Entity<ApplicationUser>()
            .ToTable("Users", "identity");

        modelBuilder.Entity<ApplicationRole>()
            .ToTable("Roles", "identity");

        modelBuilder.Entity<IdentityUserRole<Guid>>()
            .ToTable("UserRoles", "identity");

        modelBuilder.Entity<IdentityUserClaim<Guid>>()
            .ToTable("UserClaims", "identity");

        modelBuilder.Entity<IdentityUserLogin<Guid>>()
            .ToTable("UserLogins", "identity");

        modelBuilder.Entity<IdentityRoleClaim<Guid>>()
            .ToTable("RoleClaims", "identity");

        modelBuilder.Entity<IdentityUserToken<Guid>>()
            .ToTable("UserTokens", "identity");

        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(StoreXDbContext).Assembly);

        // Keep optional branch assignments referentially consistent while
        // keeping the Organization module independent from Identity.
        modelBuilder.Entity<ApplicationUser>()
            .HasOne<Branch>()
            .WithMany()
            .HasForeignKey(user => user.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        // Apply a global soft-delete filter to applicable entities.
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(ISoftDeletable).IsAssignableFrom(entityType.ClrType))
                continue;

            if (entityType.BaseType is not null)
                continue;

            var parameter = Expression.Parameter(
                entityType.ClrType,
                "entity");

            var isDeletedProperty = Expression.Call(
                typeof(EF),
                nameof(EF.Property),
                new[] { typeof(bool) },
                parameter,
                Expression.Constant(nameof(ISoftDeletable.IsDeleted)));

            var filter = Expression.Lambda(
                Expression.Not(isDeletedProperty),
                parameter);

            modelBuilder.Entity(entityType.ClrType)
                .HasQueryFilter(filter);
        }
        // Apply soft-delete filter to refresh tokens
        modelBuilder.Entity<RefreshToken>()
            .HasQueryFilter(token => !token.User.IsDeleted);
    }
}
