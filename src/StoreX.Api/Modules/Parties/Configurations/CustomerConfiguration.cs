using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StoreX.Api.Modules.Parties.Domain;

namespace StoreX.Api.Modules.Parties.Configurations;

public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers", "parties");

        PartyConfigurationHelper.Configure(builder);
    }
}
