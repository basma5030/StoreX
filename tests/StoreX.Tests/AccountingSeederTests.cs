using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Domain;
using StoreX.Api.Modules.Accounting.Seeding;
using StoreX.Api.Shared;

namespace StoreX.Tests;

public class AccountingSeederTests
{
    // "Today" for every test: 10 Feb 2026.
    private static readonly DateTime Now =
        new(2026, 2, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task SeedAsync_InDevelopment_ShouldCreateEverySystemAccountOnce()
    {
        using var context = CreateContext();

        await CreateSeeder(context).SeedAsync();

        var accounts = await context.Accounts.AsNoTracking().ToListAsync();

        foreach (var key in SystemAccountKeys.All)
        {
            var account = Assert.Single(
                accounts, candidate => candidate.SystemKey == key);

            Assert.True(account.IsPostable, $"{key} must be postable.");
            Assert.True(account.IsActive, $"{key} must be active.");
        }
    }

    [Fact]
    public async Task SeedAsync_Twice_ShouldNotDuplicateAnything()
    {
        using var context = CreateContext();

        await CreateSeeder(context).SeedAsync();
        var accountsAfterFirst = await context.Accounts.CountAsync();
        var periodsAfterFirst = await context.AccountingPeriods.CountAsync();

        await CreateSeeder(context).SeedAsync();

        Assert.Equal(accountsAfterFirst, await context.Accounts.CountAsync());
        Assert.Equal(periodsAfterFirst, await context.AccountingPeriods.CountAsync());
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Testing")]
    public async Task SeedAsync_OutsideDevelopment_ShouldNotSeedAnything(
        string environmentName)
    {
        using var context = CreateContext();

        await CreateSeeder(context, environmentName).SeedAsync();

        Assert.Equal(0, await context.Accounts.CountAsync());
        Assert.Equal(0, await context.AccountingPeriods.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_WhenAccountCodeExists_ShouldKeepItAndNotDuplicateIt()
    {
        using var context = CreateContext();

        var existing = new Account("1110", "My own cash", AccountType.Asset, true);
        context.Accounts.Add(existing);
        await context.SaveChangesAsync();

        await CreateSeeder(context).SeedAsync();

        var sameCode = await context.Accounts
            .AsNoTracking()
            .Where(account => account.Code == "1110")
            .ToListAsync();

        var kept = Assert.Single(sameCode);
        Assert.Equal(existing.Id, kept.Id);
        Assert.Equal("My own cash", kept.Name);
    }

    [Fact]
    public async Task SeedAsync_WhenSystemKeyIsTaken_ShouldNotCreateASecondOwner()
    {
        using var context = CreateContext();

        context.Accounts.Add(new Account(
            "9999",
            "Custom cash",
            AccountType.Asset,
            true,
            systemKey: SystemAccountKeys.Cash));
        await context.SaveChangesAsync();

        await CreateSeeder(context).SeedAsync();

        var owners = await context.Accounts
            .AsNoTracking()
            .Where(account => account.SystemKey == SystemAccountKeys.Cash)
            .ToListAsync();

        var owner = Assert.Single(owners);
        Assert.Equal("9999", owner.Code);
    }

    [Fact]
    public async Task SeedAsync_Hierarchy_ShouldBeConsistent()
    {
        using var context = CreateContext();

        await CreateSeeder(context).SeedAsync();

        var accounts = await context.Accounts.AsNoTracking().ToListAsync();
        var byId = accounts.ToDictionary(account => account.Id);

        foreach (var account in accounts.Where(account => account.ParentId is not null))
        {
            var parent = byId[account.ParentId!.Value];

            Assert.Equal(parent.Type, account.Type);
            Assert.False(
                parent.IsPostable,
                $"Parent {parent.Code} of {account.Code} must be a group account.");
        }
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateAnOpenPeriodForTheCurrentYear()
    {
        using var context = CreateContext();

        await CreateSeeder(context).SeedAsync();

        var period = await context.AccountingPeriods.AsNoTracking().SingleAsync();

        Assert.Equal(new DateOnly(2026, 1, 1), period.StartDate);
        Assert.Equal(new DateOnly(2026, 12, 31), period.EndDate);
        Assert.True(period.IsOpen);
    }

    [Fact]
    public async Task SeedAsync_WhenAPeriodOverlapsTheYear_ShouldNotCreateAnotherPeriod()
    {
        using var context = CreateContext();

        context.AccountingPeriods.Add(new AccountingPeriod(
            "June", new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30)));
        await context.SaveChangesAsync();

        await CreateSeeder(context).SeedAsync();

        Assert.Equal(1, await context.AccountingPeriods.CountAsync());
    }

    // ---------- Helpers ----------

    private static StoreXDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<StoreXDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new StoreXDbContext(options);
    }

    private static AccountingSeeder CreateSeeder(
        StoreXDbContext context,
        string environmentName = "Development")
    {
        return new AccountingSeeder(
            context,
            new FixedClock(Now),
            new FakeEnvironment(environmentName));
    }

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTime utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTime UtcNow { get; }
    }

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
