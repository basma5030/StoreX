using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Api.Modules.Treasury.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments", "treasury");

        TreasuryDocumentConfigurationHelper.Configure(builder);

        builder.Property(payment => payment.BranchId).IsRequired();
        builder.HasIndex(payment => payment.BranchId);

        builder.Property(payment => payment.TreasuryAccountType).IsRequired();
        builder.Property(payment => payment.TreasuryAccountId).IsRequired();

        builder.HasIndex(payment => new
        {
            payment.TreasuryAccountType,
            payment.TreasuryAccountId
        });

        builder.Property(payment => payment.SupplierId).IsRequired();
        builder.HasIndex(payment => payment.SupplierId);
    }
}
