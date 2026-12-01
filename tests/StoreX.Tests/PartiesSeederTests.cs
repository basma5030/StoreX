using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Parties.Domain;
using StoreX.Api.Modules.Parties.Seeding;

namespace StoreX.Tests;

public class PartiesSeederTests
{
    [Fact]
    public async Task SeedAsync_InDevelopment_ShouldAddCustomersAndSuppliers()
    {
        using var context = CreateContext();
        var seeder = new PartiesSeeder(context, Environment("Development"));

        await seeder.SeedAsync();

        Assert.Equal(5, await context.Customers.CountAsync());
        Assert.Equal(5, await context.Suppliers.CountAsync());
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Testing")]
    public async Task SeedAsync_OutsideDevelopment_ShouldAddNothing(
        string environmentName)
    {
        using var context = CreateContext();
        var seeder = new PartiesSeeder(context, Environment(environmentName));

        await seeder.SeedAsync();

        Assert.Equal(0, await context.Customers.CountAsync());
        Assert.Equal(0, await context.Suppliers.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_RunTwice_ShouldNotCreateDuplicates()
    {
        using var context = CreateContext();
        var seeder = new PartiesSeeder(context, Environment("Development"));

        await seeder.SeedAsync();
        await seeder.SeedAsync();

        Assert.Equal(5, await context.Customers.CountAsync());
        Assert.Equal(5, await context.Suppliers.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_WithExistingCode_ShouldSkipItAndKeepItsData()
    {
        using var context = CreateContext();

        context.Customers.Add(new Customer("CUS-002", "My Own Customer"));
        await context.SaveChangesAsync();

        var seeder = new PartiesSeeder(context, Environment("Development"));

        await seeder.SeedAsync();

        Assert.Equal(5, await context.Customers.CountAsync());

        var existing = await context.Customers
            .SingleAsync(customer => customer.Code == "CUS-002");

        Assert.Equal("My Own Customer", existing.Name);
    }

    [Fact]
    public async Task SeedAsync_ShouldIncludeArchivedAndInactiveParties()
    {
        using var context = CreateContext();
        var seeder = new PartiesSeeder(context, Environment("Development"));

        await seeder.SeedAsync();

        Assert.Single(await context.Customers
            .Where(customer => customer.IsArchived).ToListAsync());

        Assert.Single(await context.Suppliers
            .Where(supplier => supplier.IsArchived).ToListAsync());

        Assert.Single(await context.Suppliers
            .Where(supplier => !supplier.IsActive).ToListAsync());
    }

    [Fact]
    public async Task SeedAsync_ShouldIncludeACashOnlyCustomer()
    {
        using var context = CreateContext();
        var seeder = new PartiesSeeder(context, Environment("Development"));

        await seeder.SeedAsync();

        var cash = await context.Customers
            .SingleAsync(customer => customer.Code == "CUS-001");

        Assert.Equal(0m, cash.CreditLimit);

        Assert.True(await context.Customers.AnyAsync(
            customer => customer.CreditLimit > 0m));
    }

    [Fact]
    public async Task SeedAsync_ShouldGiveEachPartyAUniqueCodeInItsType()
    {
        using var context = CreateContext();
        var seeder = new PartiesSeeder(context, Environment("Development"));

        await seeder.SeedAsync();

        var customerCodes = await context.Customers
            .Select(customer => customer.Code).ToListAsync();

        var supplierCodes = await context.Suppliers
            .Select(supplier => supplier.Code).ToListAsync();

        Assert.Equal(customerCodes.Count, customerCodes.Distinct().Count());
        Assert.Equal(supplierCodes.Count, supplierCodes.Distinct().Count());
    }

    // ---------- Helpers ----------

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new StoreXDbContext(options);
    }

    private static FakeEnvironment Environment(string name) => new(name);

    private sealed class FakeEnvironment : IHostEnvironment
    {
        public FakeEnvironment(string environmentName)
        {
            EnvironmentName = environmentName;
        }

        public string EnvironmentName { get; set; }

        public string ApplicationName { get; set; } = "StoreX.Tests";

        public string ContentRootPath { get; set; } = string.Empty;

        public IFileProvider ContentRootFileProvider { get; set; } =
            new NullFileProvider();
    }
}
