using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Accounting.Domain;

namespace StoreX.Api.Modules.Accounting.Configurations;

public sealed class AccountingPeriodConfiguration
    : IEntityTypeConfiguration<AccountingPeriod>
{
    public void Configure(EntityTypeBuilder<AccountingPeriod> builder)
    {
        builder.ToTable("AccountingPeriods", "accounting");

        builder.HasKey(period => period.Id);

        builder.Property(period => period.Name)
            .IsRequired()
            .HasMaxLength(AccountingPeriod.NameMaxLength);

        builder.Property(period => period.StartDate)
            .IsRequired();

        builder.Property(period => period.EndDate)
            .IsRequired();

        builder.Property(period => period.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(period => period.ClosedBy)
            .HasMaxLength(AccountingPeriod.ClosedByMaxLength);

        builder.Property(period => period.RowVersion)
            .IsRowVersion();

        builder.HasIndex(period => new { period.StartDate, period.EndDate });

        builder.Property(period => period.CreatedBy)
            .HasMaxLength(100);

        builder.Property(period => period.UpdatedBy)
            .HasMaxLength(100);
    }
}
