using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using StoreX.Api.Infrastructure;
using StoreX.Api.Infrastructure.Authorization;
using StoreX.Api.Infrastructure.Exceptions;
using StoreX.Api.Infrastructure.Persistence;
using StoreX.Api.Infrastructure.Persistence.Identity;
using StoreX.Api.Infrastructure.Persistence.Auditing;
using StoreX.Api.Infrastructure.Seeding;
using StoreX.Api.Modules.Catalog.Application;
using StoreX.Api.Modules.Catalog.Contracts;
using StoreX.Api.Modules.Catalog.Endpoints;
using StoreX.Api.Modules.Catalog.Seeding;
using StoreX.Api.Modules.Accounting.Application;
using StoreX.Api.Modules.Accounting.Contracts;
using StoreX.Api.Modules.Accounting.Endpoints;
using StoreX.Api.Modules.Accounting.Seeding;
using StoreX.Api.Modules.Parties.Application;
using StoreX.Api.Modules.Parties.Contracts;
using StoreX.Api.Modules.Parties.Endpoints;
using StoreX.Api.Modules.Parties.Seeding;
using StoreX.Api.Modules.Treasury.Application;
using StoreX.Api.Modules.Treasury.Endpoints;
using StoreX.Api.Modules.Treasury.Seeding;
using StoreX.Api.Modules.Identity.Application;
using StoreX.Api.Modules.Identity.Application.Abstractions;
using StoreX.Api.Modules.Identity.Contracts;
using StoreX.Api.Modules.Identity.Domain;
using StoreX.Api.Modules.Identity.Endpoints;
using StoreX.Api.Modules.Identity.Seeding;
using StoreX.Api.Modules.Organization.Application;
using StoreX.Api.Modules.Organization.Contracts;
using StoreX.Api.Modules.Organization.Endpoints;
using StoreX.Api.Modules.Organization.Seeding;
using StoreX.Api.Shared;
using StoreX.Api.Shared.Authorization;


var builder = WebApplication.CreateBuilder(args);

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddHttpContextAccessor();

// Trust forwarded client addresses only from explicitly configured reverse proxies.
// The framework's loopback defaults remain trusted for local development.
builder.Services
    .AddOptions<ForwardedHeadersOptions>()
    .Configure<IConfiguration>((options, configuration) =>
    {
        options.ForwardedHeaders =
            ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;

        foreach (var proxyAddress in
                 configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
        {
            if (!IPAddress.TryParse(proxyAddress, out var proxyIp))
            {
                throw new InvalidOperationException(
                    $"ReverseProxy:KnownProxies contains an invalid IP address: '{proxyAddress}'.");
            }

            options.KnownProxies.Add(proxyIp);
        }
    });
// Register ASP.NET Core Identity
builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddRoles<ApplicationRole>()
    .AddEntityFrameworkStores<StoreXDbContext>()
    .AddDefaultTokenProviders();

// Register JWT Authentication. Resolve configuration through options so
// the final host configuration (including test and environment providers) is used.
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services
    .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IConfiguration>((options, configuration) =>
    {
        var jwtSettings = configuration.GetSection("Jwt");
        var secretKey = jwtSettings["SecretKey"];
        var issuer = jwtSettings["Issuer"];
        var audience = jwtSettings["Audience"];

        if (string.IsNullOrWhiteSpace(secretKey) ||
            Encoding.UTF8.GetByteCount(secretKey) < 32)
        {
            throw new InvalidOperationException(
                "JWT SecretKey must contain at least 32 UTF-8 bytes.");
        }

        if (string.IsNullOrWhiteSpace(issuer) ||
            string.IsNullOrWhiteSpace(audience))
        {
            throw new InvalidOperationException(
                "JWT Issuer and Audience must both be configured.");
        }

        if (!int.TryParse(jwtSettings["ExpirationInMinutes"] ?? "60", out var expirationMinutes) ||
            expirationMinutes <= 0)
        {
            throw new InvalidOperationException(
                "JWT ExpirationInMinutes must be a positive integer.");
        }

        if (!int.TryParse(jwtSettings["RefreshTokenExpirationInDays"] ?? "7", out var refreshExpirationDays) ||
            refreshExpirationDays <= 0)
        {
            throw new InvalidOperationException(
                "JWT RefreshTokenExpirationInDays must be a positive integer.");
        }

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = issuer,
            ValidAudience = audience,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(secretKey))
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var principal = context.Principal;
                var userIdValue = principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                var tokenSecurityStamp = principal?
                    .FindFirst(IdentityAuthorization.SecurityStampClaim)?.Value;

                if (!Guid.TryParse(userIdValue, out var userId) ||
                    string.IsNullOrWhiteSpace(tokenSecurityStamp))
                {
                    context.Fail("The access token is missing required identity claims.");
                    return;
                }

                var services = context.HttpContext.RequestServices;
                var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
                var user = await userManager.FindByIdAsync(userId.ToString());

                if (user is null ||
                    !user.IsActive ||
                    user.IsDeleted ||
                    !string.Equals(
                        user.SecurityStamp,
                        tokenSecurityStamp,
                        StringComparison.Ordinal))
                {
                    context.Fail("The access token has been invalidated.");
                    return;
                }

                var currentRoles = (await userManager.GetRolesAsync(user)).ToArray();
                var isSystemAdmin = currentRoles.Contains(
                    IdentityRoles.Admin,
                    StringComparer.OrdinalIgnoreCase);

                var tokenBranchValue = principal!.FindFirst("BranchId")?.Value;
                if (user.BranchId is null)
                {
                    if (tokenBranchValue is not null)
                    {
                        context.Fail("The access token branch assignment is stale.");
                        return;
                    }
                }
                else
                {
                    if (!Guid.TryParse(tokenBranchValue, out var tokenBranchId) ||
                        tokenBranchId != user.BranchId.Value)
                    {
                        context.Fail("The access token branch assignment is stale.");
                        return;
                    }

                    if (!isSystemAdmin)
                    {
                        var branchLookup = services.GetRequiredService<IBranchLookup>();
                        var branch = await branchLookup.FindByIdAsync(user.BranchId.Value);
                        if (branch is not { IsActive: true })
                        {
                            context.Fail("The user's assigned branch is inactive or archived.");
                            return;
                        }
                    }
                }

                currentRoles = currentRoles
                    .OrderBy(role => role, StringComparer.Ordinal)
                    .ToArray();
                var tokenRoles = principal.FindAll(ClaimTypes.Role)
                    .Select(claim => claim.Value)
                    .OrderBy(role => role, StringComparer.Ordinal)
                    .ToArray();

                if (!currentRoles.SequenceEqual(tokenRoles, StringComparer.Ordinal))
                {
                    context.Fail("The access token role assignments are stale.");
                    return;
                }

                var roleManager = services.GetRequiredService<RoleManager<ApplicationRole>>();
                foreach (var roleName in currentRoles)
                {
                    var role = await roleManager.FindByNameAsync(roleName);
                    if (role is null || !role.IsActive)
                    {
                        context.Fail("The access token contains an inactive role.");
                        return;
                    }
                }
            }
        };
    })
    .ValidateOnStart();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(IdentityAuthorization.AdminOnly, policy =>
        policy.RequireRole(IdentityRoles.Admin));


});
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();

builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<IUserLookup, EfUserLookup>();
builder.Services.AddScoped<IIdentityUserQuery, EfIdentityUserQuery>();
builder.Services.AddScoped<IRefreshTokenStore, EfRefreshTokenStore>();
builder.Services.AddScoped<IIdentityTransaction, EfIdentityTransaction>();
builder.Services.AddScoped<IIdentityPermissionStore, EfIdentityPermissionStore>();
builder.Services.AddScoped<AuthenticationService>();
builder.Services.AddScoped<UserManagementService>();

builder.Services.AddSingleton<IClock, SystemClock>();

// Register the central permission registry and each module's permission contribution.
builder.Services.AddSingleton<IModulePermissions, IdentityModulePermissions>();
builder.Services.AddSingleton<IModulePermissions, OrganizationModulePermissions>();
builder.Services.AddSingleton<IModulePermissions, CatalogModulePermissions>();
builder.Services.AddSingleton<IPermissionRegistry, PermissionRegistry>();

// Register Seed Infrastructure
builder.Services.AddScoped<StoreXSeederRunner>();

builder.Services.AddStoreXSeeder<OrganizationSeeder>();
builder.Services.AddStoreXSeeder<CatalogSeeder>();
builder.Services.AddStoreXSeeder<IdentityPermissionSeeder>();
builder.Services.AddStoreXSeeder<BootstrapAdminSeeder>();
builder.Services.AddStoreXSeeder<AccountingSeeder>();
builder.Services.AddStoreXSeeder<PartiesSeeder>();
builder.Services.AddStoreXSeeder<TreasurySeeder>();
builder.Services.AddScoped<BranchService>();
builder.Services.AddScoped<IBranchService>(
    serviceProvider => serviceProvider.GetRequiredService<BranchService>());
builder.Services.AddScoped<IBranchLookup>(
    serviceProvider => serviceProvider.GetRequiredService<BranchService>());

builder.Services.AddScoped<CategoryService>();
builder.Services.AddScoped<ICategoryService>(
    serviceProvider => serviceProvider.GetRequiredService<CategoryService>());

builder.Services.AddScoped<UnitService>();
builder.Services.AddScoped<IUnitService>(
    serviceProvider => serviceProvider.GetRequiredService<UnitService>());

builder.Services.AddScoped<ItemService>();
builder.Services.AddScoped<IItemService>(
    serviceProvider => serviceProvider.GetRequiredService<ItemService>());

builder.Services.AddScoped<PriceService>();
builder.Services.AddScoped<IPriceService>(
    serviceProvider => serviceProvider.GetRequiredService<PriceService>());

builder.Services.AddScoped<PriceProposalService>();
builder.Services.AddScoped<IPriceProposalService>(
    serviceProvider => serviceProvider.GetRequiredService<PriceProposalService>());

builder.Services.AddScoped<IItemLookup>(
    serviceProvider => serviceProvider.GetRequiredService<ItemService>());

// Register Accounting services
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<IAccountService>(
    serviceProvider => serviceProvider.GetRequiredService<AccountService>());
builder.Services.AddScoped<IAccountLookup>(
    serviceProvider => serviceProvider.GetRequiredService<AccountService>());
builder.Services.AddScoped<AccountingPeriodService>();
builder.Services.AddScoped<IAccountingPeriodService>(
    serviceProvider => serviceProvider.GetRequiredService<AccountingPeriodService>());
builder.Services.AddScoped<IAccountingPeriodLookup>(
    serviceProvider => serviceProvider.GetRequiredService<AccountingPeriodService>());
builder.Services.AddScoped<IPostingService, PostingService>();
builder.Services.AddScoped<IPartyLedgerQuery, PartyLedgerQuery>();
builder.Services.AddScoped<IAccountBalanceQuery, AccountBalanceQuery>();
builder.Services.AddScoped<IAccountingReportService, AccountingReportService>();

// Register Parties services
builder.Services.AddScoped<IPartyService, PartyService>();
builder.Services.AddScoped<IPartyLookup, PartyLookup>();

// Register Treasury services
builder.Services.AddScoped<ICashboxService, CashboxService>();
builder.Services.AddScoped<IBankAccountService, BankAccountService>();
builder.Services.AddScoped<IReceiptService, ReceiptService>();
builder.Services.AddScoped<IReceiptPostingService, ReceiptPostingService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IPaymentPostingService, PaymentPostingService>();
builder.Services.AddScoped<ICashTransferService, CashTransferService>();
builder.Services.AddScoped<ICashTransferPostingService, CashTransferPostingService>();
builder.Services.AddScoped<ITreasuryBalanceQuery, TreasuryBalanceQuery>();

// Register application services
builder.Services.AddOpenApi();

// Register Audit Infrastructure
builder.Services.AddScoped<AuditSaveChangesInterceptor>();

// Register StoreX database context
var connectionString = builder.Configuration
    .GetConnectionString("StoreX")
    ?? throw new InvalidOperationException(
        "Connection string 'StoreX' was not found.");

builder.Services.AddDbContext<StoreXDbContext>(
    (serviceProvider, options) =>
    {
        options.UseSqlServer(connectionString);

        options.AddInterceptors(
            serviceProvider.GetRequiredService<AuditSaveChangesInterceptor>());
    });

// Limit login attempts per client IP in addition to per-account Identity lockout.
// Forwarded headers are processed first, and only from trusted proxies.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

// Register Health Checks
builder.Services
    .AddHealthChecks()
    .AddDbContextCheck<StoreXDbContext>("database");

var app = builder.Build();
app.UseExceptionHandler();
app.UseForwardedHeaders();
app.UseRateLimiter();

// Initialize database before accepting requests.
await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider
        .GetRequiredService<StoreXDbContext>();


    if (app.Environment.IsEnvironment("Testing"))
    {
        await dbContext.Database.EnsureCreatedAsync();
    }
    else
    {
        await dbContext.Database.MigrateAsync();
    }
    var seederRunner = scope.ServiceProvider
        .GetRequiredService<StoreXSeederRunner>();

    await seederRunner.SeedAllAsync();
}

app.Logger.LogInformation(
    "StoreX database initialization completed successfully.");
app.UseAuthentication();
app.UseAuthorization();
app.MapIdentityEndpoints();
app.MapUserManagementEndpoints();

// Configure HTTP request pipeline
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

// Health Check Endpoint
app.MapHealthChecks("/health");
app.MapBranchEndpoints();
app.MapCategoryEndpoints();
app.MapUnitEndpoints();
app.MapItemEndpoints();
app.MapPriceProposalEndpoints();
app.MapAccountEndpoints();
app.MapAccountingPeriodEndpoints();
app.MapAccountingReportEndpoints();
app.MapPartyEndpoints();
app.MapPartyLedgerEndpoints();
app.MapCashboxEndpoints();
app.MapBankAccountEndpoints();
app.MapReceiptEndpoints();
app.MapPaymentEndpoints();
app.MapCashTransferEndpoints();
app.MapTreasuryBalanceEndpoints();
app.Run();

public partial class Program { }
