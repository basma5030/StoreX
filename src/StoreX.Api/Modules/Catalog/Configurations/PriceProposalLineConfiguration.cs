using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Api.Modules.Catalog.Configurations;

public sealed class PriceProposalLineConfiguration : IEntityTypeConfiguration<PriceProposalLine>
{
    public void Configure(EntityTypeBuilder<PriceProposalLine> builder)
    {
        builder.ToTable("PriceProposalLines", "catalog");

        builder.HasKey(line => line.Id);

        builder.Property(line => line.ProposedAmount)
            .IsRequired()
            .HasColumnType("decimal(18,2)");

        builder.Property(line => line.IsApproved)
            .IsRequired();

   
        builder.HasIndex(line => new { line.PriceProposalId, line.ItemId })
            .IsUnique();

        builder.HasOne<Item>()
            .WithMany()
            .HasForeignKey(line => line.ItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
