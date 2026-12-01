using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Organization.Entities;
using StoreX.Api.Modules.Parties.Domain;
using StoreX.Api.Modules.Treasury.Domain;
using StoreX.Api.Modules.Treasury.Seeding;

namespace StoreX.Tests;

public class TreasurySeederTests
{
    [Fact]
    public async Task SeedAsync_InDevelopment_ShouldAddCashboxBankAndDrafts()
    {
        using var env = new Env();
        env.AddBranch();
        env.AddParties();
        await env.SaveAsync();

        await env.Seeder("Development").SeedAsync();

        var cashbox = await env.Context.Cashboxes.SingleAsync();
        Assert.Equal("CB-001", cashbox.Code);
        Assert.Equal(env.CashLedgerId, cashbox.AccountId);

        var bank = await env.Context.BankAccounts.SingleAsync();
        Assert.Equal("BA-001", bank.Code);
        Assert.Equal(env.BankLedgerId, bank.AccountId);

        Assert.Equal(2, await env.Context.Receipts.CountAsync());
        Assert.Equal(1, await env.Context.Payments.CountAsync());
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Testing")]
    public async Task SeedAsync_OutsideDevelopment_ShouldAddNothing(
        string environmentName)
    {
        using var env = new Env();
        env.AddBranch();
        env.AddParties();
        await env.SaveAsync();

        await env.Seeder(environmentName).SeedAsync();

        Assert.Equal(0, await env.Context.Cashboxes.CountAsync());
        Assert.Equal(0, await env.Context.BankAccounts.CountAsync());
        Assert.Equal(0, await env.Context.Receipts.CountAsync());
        Assert.Equal(0, await env.Context.Payments.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_RunTwice_ShouldNotCreateDuplicates()
    {
        using var env = new Env();
        env.AddBranch();
        env.AddParties();
        await env.SaveAsync();

        var seeder = env.Seeder("Development");

        await seeder.SeedAsync();
        await seeder.SeedAsync();

        Assert.Equal(1, await env.Context.Cashboxes.CountAsync());
        Assert.Equal(1, await env.Context.BankAccounts.CountAsync());
        Assert.Equal(2, await env.Context.Receipts.CountAsync());
        Assert.Equal(1, await env.Context.Payments.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_WithoutBranch_ShouldAddOnlyTheBankAccount()
    {
        using var env = new Env();
        env.AddParties();
        await env.SaveAsync();

        await env.Seeder("Development").SeedAsync();

        Assert.Equal(0, await env.Context.Cashboxes.CountAsync());
        Assert.Equal(1, await env.Context.BankAccounts.CountAsync());
        Assert.Equal(0, await env.Context.Receipts.CountAsync());
        Assert.Equal(0, await env.Context.Payments.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_WithOnlyAnInactiveBranch_ShouldNotAddACashbox()
    {
        using var env = new Env();
        env.AddBranch(isActive: false);
        env.AddParties();
        await env.SaveAsync();

        await env.Seeder("Development").SeedAsync();

        Assert.Equal(0, await env.Context.Cashboxes.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_WithoutParties_ShouldAddAccountsButNoDocuments()
    {
        using var env = new Env();
        env.AddBranch();
        await env.SaveAsync();

        await env.Seeder("Development").SeedAsync();

        Assert.Equal(1, await env.Context.Cashboxes.CountAsync());
        Assert.Equal(1, await env.Context.BankAccounts.CountAsync());
        Assert.Equal(0, await env.Context.Receipts.CountAsync());
        Assert.Equal(0, await env.Context.Payments.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_WithExistingCashboxCode_ShouldKeepItsData()
    {
        using var env = new Env();
        var branch = env.AddBranch();
        env.AddParties();

        env.Context.Cashboxes.Add(new Cashbox(
            "CB-001", "My Own Cashbox", branch.Id, Guid.NewGuid()));
        await env.SaveAsync();

        await env.Seeder("Development").SeedAsync();

        var cashbox = await env.Context.Cashboxes.SingleAsync();
        Assert.Equal("My Own Cashbox", cashbox.Name);
    }

    [Fact]
    public async Task SeedAsync_WhenTheBranchAlreadyHasACashbox_ShouldNotAddAnother()
    {
        using var env = new Env();
        var branch = env.AddBranch();
        env.AddParties();

        env.Context.Cashboxes.Add(new Cashbox(
            "CB-777", "Existing", branch.Id, Guid.NewGuid()));
        await env.SaveAsync();

        await env.Seeder("Development").SeedAsync();

        var cashbox = await env.Context.Cashboxes.SingleAsync();
        Assert.Equal("CB-777", cashbox.Code);

        // Only the bank receipt is left: nothing to receive into the cashbox.
        Assert.Equal(1, await env.Context.Receipts.CountAsync());
        Assert.Equal(0, await env.Context.Payments.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_WithoutACashLedgerAccount_ShouldNotAddACashbox()
    {
        using var env = new Env(withCashLedger: false);
        env.AddBranch();
        env.AddParties();
        await env.SaveAsync();

        await env.Seeder("Development").SeedAsync();

        Assert.Equal(0, await env.Context.Cashboxes.CountAsync());
        Assert.Equal(1, await env.Context.BankAccounts.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_WhenTheCashLedgerIsAlreadyUsed_ShouldNotAddACashbox()
    {
        using var env = new Env();
        env.AddBranch();
        env.AddParties();

        env.Context.BankAccounts.Add(new BankAccount(
            "BA-009", "Other", "Other Bank", "999", env.CashLedgerId));
        await env.SaveAsync();

        await env.Seeder("Development").SeedAsync();

        Assert.Equal(0, await env.Context.Cashboxes.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateDraftDocumentsWithoutJournalEntries()
    {
        using var env = new Env();
        env.AddBranch();
        env.AddParties();
        await env.SaveAsync();

        await env.Seeder("Development").SeedAsync();

        var receipts = await env.Context.Receipts.ToListAsync();
        var payments = await env.Context.Payments.ToListAsync();

        Assert.All(receipts, receipt =>
        {
            Assert.Equal(DocumentStatus.Draft, receipt.Status);
            Assert.Null(receipt.JournalEntryId);
        });

        Assert.All(payments, payment =>
        {
            Assert.Equal(DocumentStatus.Draft, payment.Status);
            Assert.Null(payment.JournalEntryId);
        });

        Assert.Equal(
            new[] { "RCT-000001", "RCT-000002" },
            receipts.Select(receipt => receipt.Number).OrderBy(n => n).ToArray());
        Assert.Equal("PAY-000001", Assert.Single(payments).Number);
    }

    // ---------- Helpers ----------

    private sealed class Env : IDisposable
    {
        private readonly TreasuryFakeSystemKeyLookup _accounts = new();

        public Env(bool withCashLedger = true)
        {
            var options = new DbContextOptionsBuilder<StoreXDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            Context = new StoreXDbContext(options);

            if (withCashLedger)
                _accounts.Add(SystemAccountKeys.Cash, CashLedgerId);

            _accounts.Add(SystemAccountKeys.Bank, BankLedgerId);
        }

        public StoreXDbContext Context { get; }
        public Guid CashLedgerId { get; } = Guid.NewGuid();
        public Guid BankLedgerId { get; } = Guid.NewGuid();

        public TreasurySeeder Seeder(string environmentName) =>
            new(Context, new FakeEnvironment(environmentName), _accounts);

        public Branch AddBranch(bool isActive = true)
        {
            var branch = new Branch("BR-001", "Main Branch", "Cairo");
            branch.SetActive(isActive);
            Context.Branches.Add(branch);

            return branch;
        }

        public void AddParties()
        {
            Context.Customers.Add(new Customer("CUS-002", "Al Nour Trading"));
            Context.Suppliers.Add(new Supplier("SUP-001", "Egypt Food Supplies"));
        }

        public Task SaveAsync() => Context.SaveChangesAsync();

        public void Dispose() => Context.Dispose();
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
