using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Accounting.Domain;

namespace StoreX.Api.Modules.Accounting.Configurations;

public sealed class JournalLineConfiguration
    : IEntityTypeConfiguration<JournalLine>
{
    public void Configure(EntityTypeBuilder<JournalLine> builder)
    {
        builder.ToTable("JournalLines", "accounting");

        builder.HasKey(line => line.Id);

        builder.Property(line => line.JournalEntryId)
            .IsRequired();

        builder.Property(line => line.LineNumber)
            .IsRequired();

        builder.Property(line => line.AccountId)
            .IsRequired();

        builder.Property(line => line.Debit)
            .IsRequired()
            .HasColumnType("decimal(18,2)");

        builder.Property(line => line.Credit)
            .IsRequired()
            .HasColumnType("decimal(18,2)");

        builder.Property(line => line.PartyType)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(line => line.Description)
            .HasMaxLength(JournalLine.DescriptionMaxLength);

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(line => line.AccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(line => new { line.JournalEntryId, line.LineNumber })
            .IsUnique();

        builder.HasIndex(line => line.AccountId);

        // Used by party statements and balances.
        builder.HasIndex(line => new { line.PartyType, line.PartyId })
            .HasFilter("[PartyId] IS NOT NULL");
    }
}
