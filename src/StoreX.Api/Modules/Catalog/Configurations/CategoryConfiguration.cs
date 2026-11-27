using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Api.Modules.Catalog.Configurations;

public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("Categories", "catalog");

        builder.HasKey(category => category.Id);

        builder.Property(category => category.Code)
            .IsRequired()
            .HasMaxLength(20);

        builder.HasIndex(category => category.Code)
            .IsUnique();

        builder.Property(category => category.Name)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(category => category.IsActive)
            .IsRequired();

        builder.Property(category => category.CreatedBy)
            .HasMaxLength(100);

        builder.Property(category => category.UpdatedBy)
            .HasMaxLength(100);

        builder.Property(category => category.DeletedBy)
            .HasMaxLength(100);
    }
}
