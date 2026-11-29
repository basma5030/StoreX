using StoreX.Api.Infrastructure.Seeding;

namespace StoreX.Api.Modules.Catalog.Seeding;

public sealed class CatalogSeeder : IStoreXSeeder
{
    public Task SeedAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Demo data will be seeded here when business data is available. مجبتش داتا لسه 

        return Task.CompletedTask;
    }
}
