using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Accounting.Domain;

namespace StoreX.Api.Modules.Accounting.Configurations;

public sealed class JournalEntryConfiguration
    : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> builder)
    {
        builder.ToTable("JournalEntries", "accounting");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.BranchId)
            .IsRequired();

        builder.Property(entry => entry.EntryDate)
            .IsRequired();

        builder.Property(entry => entry.AccountingPeriodId)
            .IsRequired();

        builder.Property(entry => entry.SourceType)
            .IsRequired()
            .HasMaxLength(JournalEntry.SourceTypeMaxLength);

        builder.Property(entry => entry.SourceId)
            .IsRequired();

        builder.Property(entry => entry.Description)
            .IsRequired()
            .HasMaxLength(JournalEntry.DescriptionMaxLength);

        builder.Property(entry => entry.ReversalReason)
            .HasMaxLength(JournalEntry.ReversalReasonMaxLength);

        builder.Property(entry => entry.CreatedBy)
            .HasMaxLength(100);

        builder.Property(entry => entry.UpdatedBy)
            .HasMaxLength(100);

        builder.Ignore(entry => entry.TotalDebit);
        builder.Ignore(entry => entry.TotalCredit);

        builder.HasMany(entry => entry.Lines)
            .WithOne()
            .HasForeignKey(line => line.JournalEntryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(entry => entry.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne<AccountingPeriod>()
            .WithMany()
            .HasForeignKey(entry => entry.AccountingPeriodId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<JournalEntry>()
            .WithMany()
            .HasForeignKey(entry => entry.ReversalOfEntryId)
            .OnDelete(DeleteBehavior.Restrict);

        // One journal entry per business source document.
        builder.HasIndex(entry => new { entry.SourceType, entry.SourceId })
            .IsUnique();

        // An entry can be reversed only once.
        builder.HasIndex(entry => entry.ReversalOfEntryId)
            .IsUnique()
            .HasFilter("[ReversalOfEntryId] IS NOT NULL");

        builder.HasIndex(entry => entry.EntryDate);
        builder.HasIndex(entry => entry.AccountingPeriodId);
        builder.HasIndex(entry => entry.BranchId);
    }
}
