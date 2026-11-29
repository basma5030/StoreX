
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Modules.Identity.Configurations;

public sealed class ApplicationRoleConfiguration
    : IEntityTypeConfiguration<ApplicationRole>
{
    public void Configure(EntityTypeBuilder<ApplicationRole> builder)

    {
        builder.ToTable("Roles", "identity");
        builder.Property(role => role.IsActive)
            .IsRequired();

        builder.HasIndex(role => role.IsActive);
    }
}

