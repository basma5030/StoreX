using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Api.Modules.Treasury.Configurations;

public sealed class CashboxConfiguration : IEntityTypeConfiguration<Cashbox>
{
    public void Configure(EntityTypeBuilder<Cashbox> builder)
    {
        builder.ToTable("Cashboxes", "treasury");

        builder.HasKey(cashbox => cashbox.Id);

        builder.Property(cashbox => cashbox.Code)
            .IsRequired()
            .HasMaxLength(Cashbox.CodeMaxLength);

        builder.HasIndex(cashbox => cashbox.Code)
            .IsUnique();

        builder.Property(cashbox => cashbox.Name)
            .IsRequired()
            .HasMaxLength(Cashbox.NameMaxLength);

        builder.Property(cashbox => cashbox.BranchId)
            .IsRequired();

        // One cashbox per branch.
        builder.HasIndex(cashbox => cashbox.BranchId)
            .IsUnique();

        builder.Property(cashbox => cashbox.AccountId)
            .IsRequired();

        builder.HasIndex(cashbox => cashbox.AccountId);

        builder.Property(cashbox => cashbox.IsActive)
            .IsRequired();

        builder.Property(cashbox => cashbox.CreatedBy)
            .HasMaxLength(100);

        builder.Property(cashbox => cashbox.UpdatedBy)
            .HasMaxLength(100);
    }
}
