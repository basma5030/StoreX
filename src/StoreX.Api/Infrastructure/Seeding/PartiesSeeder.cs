using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Seeding;
using StoreX.Api.Modules.Parties.Domain;

namespace StoreX.Api.Modules.Parties.Seeding;

/// <summary>
/// Adds demo customers and suppliers. Runs in Development only.
/// Safe to run again: a party whose code already exists is skipped.
/// </summary>
public sealed class PartiesSeeder : IStoreXSeeder
{
    private readonly StoreXDbContext _dbContext;
    private readonly IHostEnvironment _environment;

    public PartiesSeeder(
        StoreXDbContext dbContext,
        IHostEnvironment environment)
    {
        _dbContext = dbContext;
        _environment = environment;
    }

    public async Task SeedAsync(
        CancellationToken cancellationToken = default)
    {
        if (!_environment.IsDevelopment())
            return;

        await AddMissingAsync(
            _dbContext.Customers, BuildCustomers(), cancellationToken);

        await AddMissingAsync(
            _dbContext.Suppliers, BuildSuppliers(), cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private static async Task AddMissingAsync<TParty>(
        DbSet<TParty> set,
        List<TParty> candidates,
        CancellationToken cancellationToken)
        where TParty : Party
    {
        var codes = candidates.Select(candidate => candidate.Code).ToList();

        var existingCodes = await set
            .Where(party => codes.Contains(party.Code))
            .Select(party => party.Code)
            .ToListAsync(cancellationToken);

        foreach (var candidate in candidates)
        {
            if (!existingCodes.Contains(candidate.Code))
                set.Add(candidate);
        }
    }

    private static List<Customer> BuildCustomers()
    {
        var oldCustomer = new Customer(
            "CUS-005", "Old Customer", notes: "Demo archived customer");
        oldCustomer.Archive();

        return
        [
            new Customer(
                "CUS-001", "Cash Customer",
                notes: "Walk-in customer, cash only"),

            new Customer(
                "CUS-002", "Al Nour Trading",
                "0100000002", "accounts@alnour.example.com",
                "12 Tahrir St, Cairo", "TAX-1002", 50000m),

            new Customer(
                "CUS-003", "Delta Supermarket",
                "0100000003", "buying@delta.example.com",
                "Mansoura", "TAX-1003", 25000m),

            new Customer(
                "CUS-004", "Cairo Pharmacy",
                "0100000004", null,
                "Nasr City, Cairo", null, 10000m),

            oldCustomer
        ];
    }

    private static List<Supplier> BuildSuppliers()
    {
        var formerSupplier = new Supplier(
            "SUP-004", "Former Supplier", notes: "Demo archived supplier");
        formerSupplier.Archive();

        var pausedSupplier = new Supplier(
            "SUP-005", "Paused Supplier", notes: "Demo inactive supplier");
        pausedSupplier.SetActive(false);

        return
        [
            new Supplier(
                "SUP-001", "Egypt Food Supplies",
                "0120000001", "sales@egyptfood.example.com",
                "10th of Ramadan City", "TAX-2001", 100000m),

            new Supplier(
                "SUP-002", "Nile Packaging",
                "0120000002", "orders@nilepack.example.com",
                "Giza", "TAX-2002", 40000m),

            new Supplier(
                "SUP-003", "Alex Electronics",
                "0120000003", null,
                "Alexandria", "TAX-2003"),

            formerSupplier,
            pausedSupplier
        ];
    }
}
