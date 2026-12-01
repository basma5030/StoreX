using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Accounting.Domain;

namespace StoreX.Api.Modules.Accounting.Configurations;

public sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("Accounts", "accounting");

        builder.HasKey(account => account.Id);

        builder.Property(account => account.Code)
            .IsRequired()
            .HasMaxLength(Account.CodeMaxLength);

        builder.HasIndex(account => account.Code)
            .IsUnique();

        builder.Property(account => account.Name)
            .IsRequired()
            .HasMaxLength(Account.NameMaxLength);

        builder.Property(account => account.Type)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(account => account.IsPostable)
            .IsRequired();

        builder.Property(account => account.IsActive)
            .IsRequired();

        builder.Property(account => account.SystemKey)
            .HasMaxLength(Account.SystemKeyMaxLength);

        builder.HasIndex(account => account.SystemKey)
            .IsUnique()
            .HasFilter("[SystemKey] IS NOT NULL");

        builder.Property(account => account.RowVersion)
            .IsRowVersion();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(account => account.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(account => account.ParentId);

        builder.Property(account => account.CreatedBy)
            .HasMaxLength(100);

        builder.Property(account => account.UpdatedBy)
            .HasMaxLength(100);
    }
}
