using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Api.Modules.Treasury.Configurations;

public sealed class CashTransferConfiguration : IEntityTypeConfiguration<CashTransfer>
{
    public void Configure(EntityTypeBuilder<CashTransfer> builder)
    {
        builder.ToTable("CashTransfers", "treasury");

        TreasuryDocumentConfigurationHelper.Configure(builder);

        builder.Property(transfer => transfer.FromCashboxId).IsRequired();
        builder.HasIndex(transfer => transfer.FromCashboxId);

        builder.Property(transfer => transfer.ToCashboxId).IsRequired();
        builder.HasIndex(transfer => transfer.ToCashboxId);
    }
}
