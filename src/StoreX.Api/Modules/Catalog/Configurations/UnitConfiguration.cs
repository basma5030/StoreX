using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Api.Modules.Catalog.Configurations;

public sealed class UnitConfiguration : IEntityTypeConfiguration<Unit>
{
    public void Configure(EntityTypeBuilder<Unit> builder)
    {
        builder.ToTable("Units", "catalog");

        builder.HasKey(unit => unit.Id);

        builder.Property(unit => unit.Code)
            .IsRequired()
            .HasMaxLength(20);

        builder.HasIndex(unit => unit.Code)
            .IsUnique();

        builder.Property(unit => unit.Name)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(unit => unit.IsActive)
            .IsRequired();

        builder.Property(unit => unit.CreatedBy)
            .HasMaxLength(100);

        builder.Property(unit => unit.UpdatedBy)
            .HasMaxLength(100);

        builder.Property(unit => unit.DeletedBy)
            .HasMaxLength(100);
    }
}
