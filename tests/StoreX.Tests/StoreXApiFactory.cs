using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.InMemory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Persistence.Auditing;

namespace StoreX.Tests;

public sealed class StoreXApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName =
        $"StoreX.Tests.{Guid.NewGuid():N}";

    private readonly IReadOnlyDictionary<string, string?> _additionalConfiguration;

    public StoreXApiFactory(
        IReadOnlyDictionary<string, string?>? additionalConfiguration = null)
    {
        _additionalConfiguration = additionalConfiguration
            ?? new Dictionary<string, string?>();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            var testConfiguration = new Dictionary<string, string?>
            {
                ["ConnectionStrings:StoreX"] = "Testing",
                ["Jwt:SecretKey"] = "StoreX-Integration-Tests-Only-Secret-Key-2026!",
                ["Jwt:Issuer"] = "StoreX.Tests",
                ["Jwt:Audience"] = "StoreX.Tests"
            };

            foreach (var (key, value) in _additionalConfiguration)
                testConfiguration[key] = value;

            configuration.AddInMemoryCollection(testConfiguration);
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<StoreXDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<StoreXDbContext>>();
            services.RemoveAll<StoreXDbContext>();

            services.AddDbContext<StoreXDbContext>(
                (serviceProvider, options) =>
                {
                    options.UseInMemoryDatabase(_databaseName);
                    options.ConfigureWarnings(warnings =>
                        warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning));

                    options.AddInterceptors(
                        serviceProvider.GetRequiredService<AuditSaveChangesInterceptor>());
                });
        });
    }
}
