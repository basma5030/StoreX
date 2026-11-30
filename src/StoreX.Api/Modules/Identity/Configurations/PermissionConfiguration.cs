using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Modules.Identity.Configurations;

public sealed class PermissionConfiguration
    : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("Permissions", "identity");

        builder.HasKey(permission => permission.Id);

        builder.Property(permission => permission.Code)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(permission => permission.Description)
            .HasMaxLength(300);

        builder.HasIndex(permission => permission.Code)
            .IsUnique();
    }
}
