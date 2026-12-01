using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Api.Modules.Treasury.Configurations;

/// <summary>Column rules shared by receipts, payments and cash transfers.</summary>
internal static class TreasuryDocumentConfigurationHelper
{
    public static void Configure<TDocument>(EntityTypeBuilder<TDocument> builder)
        where TDocument : TreasuryDocument
    {
        builder.HasKey(document => document.Id);

        builder.Property(document => document.Number)
            .IsRequired()
            .HasMaxLength(TreasuryDocument.NumberMaxLength);

        builder.HasIndex(document => document.Number)
            .IsUnique();

        builder.Property(document => document.Date)
            .IsRequired();

        builder.HasIndex(document => document.Date);

        builder.Property(document => document.Amount)
            .HasColumnType("decimal(18,2)")
            .IsRequired();

        builder.Property(document => document.Description)
            .HasMaxLength(TreasuryDocument.DescriptionMaxLength);

        builder.Property(document => document.Status)
            .IsRequired();

        builder.HasIndex(document => document.Status);

        // A journal entry belongs to one document only.
        builder.HasIndex(document => document.JournalEntryId)
            .IsUnique()
            .HasFilter("[JournalEntryId] IS NOT NULL");

        builder.HasIndex(document => document.ReversalJournalEntryId)
            .IsUnique()
            .HasFilter("[ReversalJournalEntryId] IS NOT NULL");

        builder.Property(document => document.ReversalReason)
            .HasMaxLength(TreasuryDocument.ReversalReasonMaxLength);

        builder.Property(document => document.RowVersion)
            .IsRowVersion();

        builder.Property(document => document.CreatedBy)
            .HasMaxLength(100);

        builder.Property(document => document.UpdatedBy)
            .HasMaxLength(100);
    }
}
