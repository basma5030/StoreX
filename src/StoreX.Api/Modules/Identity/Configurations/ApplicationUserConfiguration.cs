
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Identity.Domain;

namespace StoreX.Api.Modules.Identity.Configurations;

public sealed class ApplicationUserConfiguration
    : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(user => user.DisplayName)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(user => user.CreatedBy)
            .HasMaxLength(100);

        builder.Property(user => user.UpdatedBy)
            .HasMaxLength(100);

        builder.Property(user => user.DeletedBy)
            .HasMaxLength(100);

        builder.HasIndex(user => user.BranchId);

        builder.HasIndex(user => user.IsActive);
    }
}
