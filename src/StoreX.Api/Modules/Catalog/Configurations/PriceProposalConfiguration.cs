using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Catalog.Domain;

namespace StoreX.Api.Modules.Catalog.Configurations;

public sealed class PriceProposalConfiguration : IEntityTypeConfiguration<PriceProposal>
{
    public void Configure(EntityTypeBuilder<PriceProposal> builder)
    {
        builder.ToTable("PriceProposals", "catalog");

        builder.HasKey(proposal => proposal.Id);

        builder.Property(proposal => proposal.Status)
            .IsRequired();

        
        builder.Property(proposal => proposal.RowVersion)
            .IsRowVersion();

       
        builder.HasMany(proposal => proposal.Lines)
            .WithOne()
            .HasForeignKey(line => line.PriceProposalId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(proposal => proposal.CreatedBy)
            .HasMaxLength(100);

        builder.Property(proposal => proposal.UpdatedBy)
            .HasMaxLength(100);
    }
}
