using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Api.Modules.Catalog.Configurations;

public sealed class ItemConfiguration : IEntityTypeConfiguration<Item>
{
    public void Configure(EntityTypeBuilder<Item> builder)
    {
        builder.ToTable("Items", "catalog");

        builder.HasKey(item => item.Id);

        builder.Property(item => item.Code)
            .IsRequired()
            .HasMaxLength(50);

        builder.HasIndex(item => item.Code)
            .IsUnique();

        builder.Property(item => item.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(item => item.IsActive)
            .IsRequired();

        builder.Property(item => item.CreatedBy)
            .HasMaxLength(100);

        builder.Property(item => item.UpdatedBy)
            .HasMaxLength(100);

        builder.Property(item => item.DeletedBy)
            .HasMaxLength(100);

        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(item => item.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(item => item.UnitId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
