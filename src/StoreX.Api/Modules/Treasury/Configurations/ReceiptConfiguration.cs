using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Api.Modules.Treasury.Configurations;

public sealed class ReceiptConfiguration : IEntityTypeConfiguration<Receipt>
{
    public void Configure(EntityTypeBuilder<Receipt> builder)
    {
        builder.ToTable("Receipts", "treasury");

        TreasuryDocumentConfigurationHelper.Configure(builder);

        builder.Property(receipt => receipt.BranchId).IsRequired();
        builder.HasIndex(receipt => receipt.BranchId);

        builder.Property(receipt => receipt.TreasuryAccountType).IsRequired();
        builder.Property(receipt => receipt.TreasuryAccountId).IsRequired();

        builder.HasIndex(receipt => new
        {
            receipt.TreasuryAccountType,
            receipt.TreasuryAccountId
        });

        builder.Property(receipt => receipt.CustomerId).IsRequired();
        builder.HasIndex(receipt => receipt.CustomerId);
    }
}
