using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Parties.Domain;

namespace StoreX.Api.Modules.Parties.Configurations;

/// <summary>
/// Column rules shared by the customer and supplier tables.
/// </summary>
internal static class PartyConfigurationHelper
{
    public static void Configure<TParty>(EntityTypeBuilder<TParty> builder)
        where TParty : Party
    {
        builder.HasKey(party => party.Id);

        builder.Property(party => party.Code)
            .IsRequired()
            .HasMaxLength(Party.CodeMaxLength);

        builder.HasIndex(party => party.Code)
            .IsUnique();

        builder.Property(party => party.Name)
            .IsRequired()
            .HasMaxLength(Party.NameMaxLength);

        builder.HasIndex(party => party.Name);

        builder.Property(party => party.Phone)
            .HasMaxLength(Party.PhoneMaxLength);

        builder.Property(party => party.Email)
            .HasMaxLength(Party.EmailMaxLength);

        builder.Property(party => party.Address)
            .HasMaxLength(Party.AddressMaxLength);

        builder.Property(party => party.TaxNumber)
            .HasMaxLength(Party.TaxNumberMaxLength);

        builder.Property(party => party.CreditLimit)
            .HasColumnType("decimal(18,2)")
            .IsRequired();

        builder.Property(party => party.Notes)
            .HasMaxLength(Party.NotesMaxLength);

        builder.Property(party => party.IsActive)
            .IsRequired();

        builder.Property(party => party.IsArchived)
            .IsRequired();

        builder.Ignore(party => party.PartyType);

        builder.Property(party => party.CreatedBy)
            .HasMaxLength(100);

        builder.Property(party => party.UpdatedBy)
            .HasMaxLength(100);
    }
}
