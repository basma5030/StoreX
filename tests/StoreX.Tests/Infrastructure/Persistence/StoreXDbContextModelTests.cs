using Microsoft.EntityFrameworkCore;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Modules.Organization.Entities;

namespace StoreX.Tests.Infrastructure.Persistence;

public sealed class StoreXDbContextModelTests
{
    [Fact]
    public void Model_ShouldMatchLatestMigrationSnapshot()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseSqlServer("Server=(localdb)\\\\MSSQLLocalDB;Database=StoreX_ModelValidation;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        using var context = new StoreXDbContext(options);

        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public void UserBranchRelationship_ShouldBeOptionalAndRestrictDelete()
    {
        using var context = CreateContext();
        var user = context.Model.FindEntityType(typeof(ApplicationUser));
        Assert.NotNull(user);

        var foreignKey = Assert.Single(
            user.GetForeignKeys(),
            key => key.Properties.Any(
                property => property.Name == nameof(ApplicationUser.BranchId)));

        Assert.Equal(typeof(Branch), foreignKey.PrincipalEntityType.ClrType);
        Assert.False(foreignKey.IsRequired);
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
    }

    [Fact]
    public void RefreshToken_ShouldHaveUserAndRevocationCompositeIndex()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(RefreshToken));
        Assert.NotNull(entity);

        Assert.Contains(
            entity.GetIndexes(),
            index => index.Properties.Select(property => property.Name)
                .SequenceEqual(new[]
                {
                    nameof(RefreshToken.UserId),
                    nameof(RefreshToken.RevokedAtUtc)
                }));
    }

    [Fact]
    public void BranchCode_ShouldRemainUniqueAcrossSoftDeletedRows()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(Branch));
        Assert.NotNull(entity);

        Assert.Contains(
            entity.GetIndexes(),
            index => index.IsUnique &&
                     index.Properties.Single().Name == nameof(Branch.Code) &&
                     index.GetFilter() is null);
    }

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new StoreXDbContext(options);
    }
}
