using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Parties.Application;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Parties.Domain;

namespace StoreX.Tests;

public class PartyLookupTests
{
    // ---------- FindAsync ----------

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task FindAsync_WithExistingParty_ShouldReturnLimitedData(
        PartyType type)
    {
        using var context = CreateContext();
        var party = await AddAsync(context, type, "P-001", "Ahmed Store");
        var lookup = new PartyLookup(context);

        var found = await lookup.FindAsync(type, party.Id);

        Assert.NotNull(found);
        Assert.Equal(type, found.PartyType);
        Assert.Equal(party.Id, found.Id);
        Assert.Equal("P-001", found.Code);
        Assert.Equal("Ahmed Store", found.Name);
        Assert.True(found.IsActive);
        Assert.False(found.IsArchived);
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task FindAsync_WithUnknownId_ShouldReturnNull(PartyType type)
    {
        using var context = CreateContext();
        var lookup = new PartyLookup(context);

        var found = await lookup.FindAsync(type, Guid.NewGuid());

        Assert.Null(found);
    }

    [Fact]
    public async Task FindAsync_WithTheOtherPartyType_ShouldReturnNull()
    {
        using var context = CreateContext();
        var customer = await AddAsync(context, PartyType.Customer, "C-001");
        var lookup = new PartyLookup(context);

        var found = await lookup.FindAsync(PartyType.Supplier, customer.Id);

        Assert.Null(found);
    }

    [Theory]
    [InlineData(PartyType.Customer)]
    [InlineData(PartyType.Supplier)]
    public async Task FindAsync_WithArchivedParty_ShouldStillReturnIt(
        PartyType type)
    {
        using var context = CreateContext();
        var party = await AddAsync(context, type, "P-001");
        party.Archive();
        await context.SaveChangesAsync();

        var lookup = new PartyLookup(context);

        var found = await lookup.FindAsync(type, party.Id);

        Assert.NotNull(found);
        Assert.True(found.IsArchived);
    }

    [Fact]
    public async Task FindAsync_WithInactiveParty_ShouldReturnItWithFlag()
    {
        using var context = CreateContext();
        var party = await AddAsync(context, PartyType.Customer, "C-001");
        party.SetActive(false);
        await context.SaveChangesAsync();

        var lookup = new PartyLookup(context);

        var found = await lookup.FindAsync(PartyType.Customer, party.Id);

        Assert.NotNull(found);
        Assert.False(found.IsActive);
    }

    [Fact]
    public async Task FindAsync_WithUndefinedPartyType_ShouldThrow()
    {
        using var context = CreateContext();
        var lookup = new PartyLookup(context);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => lookup.FindAsync((PartyType)99, Guid.NewGuid()));
    }

    // ---------- FindManyAsync ----------

    [Fact]
    public async Task FindManyAsync_ShouldReturnFoundPartiesInKeyOrderAndSkipMissing()
    {
        using var context = CreateContext();
        var customer = await AddAsync(context, PartyType.Customer, "C-001");
        var supplier = await AddAsync(context, PartyType.Supplier, "S-001");
        var lookup = new PartyLookup(context);

        var found = await lookup.FindManyAsync(new[]
        {
            new PartyKey(PartyType.Supplier, supplier.Id),
            new PartyKey(PartyType.Customer, Guid.NewGuid()),
            new PartyKey(PartyType.Customer, customer.Id)
        });

        Assert.Equal(2, found.Count);
        Assert.Equal(supplier.Id, found[0].Id);
        Assert.Equal(PartyType.Supplier, found[0].PartyType);
        Assert.Equal(customer.Id, found[1].Id);
        Assert.Equal(PartyType.Customer, found[1].PartyType);
    }

    [Fact]
    public async Task FindManyAsync_WithNoKeys_ShouldReturnEmptyList()
    {
        using var context = CreateContext();
        var lookup = new PartyLookup(context);

        var found = await lookup.FindManyAsync(Array.Empty<PartyKey>());

        Assert.Empty(found);
    }

    [Fact]
    public async Task FindManyAsync_WithDuplicateKeys_ShouldReturnEachPartyOnce()
    {
        using var context = CreateContext();
        var customer = await AddAsync(context, PartyType.Customer, "C-001");
        var lookup = new PartyLookup(context);

        var key = new PartyKey(PartyType.Customer, customer.Id);

        var found = await lookup.FindManyAsync(new[] { key, key });

        Assert.Single(found);
    }

    [Fact]
    public async Task FindManyAsync_WithKeyOfTheWrongType_ShouldSkipIt()
    {
        using var context = CreateContext();
        var customer = await AddAsync(context, PartyType.Customer, "C-001");
        var lookup = new PartyLookup(context);

        var found = await lookup.FindManyAsync(new[]
        {
            new PartyKey(PartyType.Supplier, customer.Id)
        });

        Assert.Empty(found);
    }

    [Fact]
    public async Task FindManyAsync_ShouldReturnArchivedAndInactiveParties()
    {
        using var context = CreateContext();
        var archived = await AddAsync(context, PartyType.Customer, "C-001");
        var inactive = await AddAsync(context, PartyType.Supplier, "S-001");
        archived.Archive();
        inactive.SetActive(false);
        await context.SaveChangesAsync();

        var lookup = new PartyLookup(context);

        var found = await lookup.FindManyAsync(new[]
        {
            new PartyKey(PartyType.Customer, archived.Id),
            new PartyKey(PartyType.Supplier, inactive.Id)
        });

        Assert.Equal(2, found.Count);
        Assert.True(found[0].IsArchived);
        Assert.False(found[1].IsActive);
    }

    [Fact]
    public async Task FindManyAsync_WithNullKeys_ShouldThrow()
    {
        using var context = CreateContext();
        var lookup = new PartyLookup(context);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => lookup.FindManyAsync(null!));
    }

    // ---------- Registration ----------

    [Fact]
    public async Task IPartyLookup_ShouldBeRegisteredAndSeeCreatedParties()
    {
        using var factory = new StoreXApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/parties/customers",
            new { code = "C-001", name = "Ahmed Store" });

        var created = await response.Content.ReadFromJsonAsync<PartyResponse>();
        Assert.NotNull(created);

        using var scope = factory.Services.CreateScope();

        var lookup = scope.ServiceProvider.GetRequiredService<IPartyLookup>();

        var found = await lookup.FindAsync(PartyType.Customer, created.Id);

        Assert.NotNull(found);
        Assert.Equal("C-001", found.Code);
    }

    // ---------- Helpers ----------

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new StoreXDbContext(options);
    }

    private static async Task<Party> AddAsync(
        StoreXDbContext context,
        PartyType type,
        string code,
        string name = "Test Party")
    {
        Party party = type == PartyType.Customer
            ? new Customer(code, name)
            : new Supplier(code, name);

        if (party is Customer customer)
            context.Customers.Add(customer);
        else
            context.Suppliers.Add((Supplier)party);

        await context.SaveChangesAsync();

        return party;
    }
}
