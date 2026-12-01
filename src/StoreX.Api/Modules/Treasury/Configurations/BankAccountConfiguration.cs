using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Treasury.Domain;

namespace StoreX.Api.Modules.Treasury.Configurations;

public sealed class BankAccountConfiguration : IEntityTypeConfiguration<BankAccount>
{
    public void Configure(EntityTypeBuilder<BankAccount> builder)
    {
        builder.ToTable("BankAccounts", "treasury");

        builder.HasKey(account => account.Id);

        builder.Property(account => account.Code)
            .IsRequired()
            .HasMaxLength(BankAccount.CodeMaxLength);

        builder.HasIndex(account => account.Code)
            .IsUnique();

        builder.Property(account => account.Name)
            .IsRequired()
            .HasMaxLength(BankAccount.NameMaxLength);

        builder.Property(account => account.BankName)
            .IsRequired()
            .HasMaxLength(BankAccount.BankNameMaxLength);

        builder.Property(account => account.AccountNumber)
            .IsRequired()
            .HasMaxLength(BankAccount.AccountNumberMaxLength);

        builder.Property(account => account.AccountId)
            .IsRequired();

        builder.HasIndex(account => account.AccountId);

        builder.Property(account => account.IsActive)
            .IsRequired();

        builder.Property(account => account.CreatedBy)
            .HasMaxLength(100);

        builder.Property(account => account.UpdatedBy)
            .HasMaxLength(100);
    }
}
