using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Api.Modules.Catalog.Configurations;

public sealed class PriceConfiguration : IEntityTypeConfiguration<Price>
{
    public void Configure(EntityTypeBuilder<Price> builder)
    {
        builder.ToTable("Prices", "catalog");

        builder.HasKey(price => price.Id);

        builder.Property(price => price.Amount)
            .IsRequired()
            .HasColumnType("decimal(18,2)");

        builder.Property(price => price.ValidFromUtc)
            .IsRequired()
            .HasColumnType("datetime2");

        builder.Property(price => price.ValidToUtc)
            .HasColumnType("datetime2");

       
        builder.HasOne<Item>()
            .WithMany()
            .HasForeignKey(price => price.ItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(price => price.CreatedBy)
            .HasMaxLength(100);

        builder.Property(price => price.UpdatedBy)
            .HasMaxLength(100);
    }
}
