using System.Text;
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
// Register ASP.NET Core Identity
builder.Services
    .AddIdentityCore<ApplicationUser>()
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
        var secretKey = jwtSettings["SecretKey"]
            ?? throw new InvalidOperationException("JWT SecretKey is missing.");

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings["Issuer"],
            ValidAudience = jwtSettings["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(secretKey))
        };
    });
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
builder.Services.AddSingleton<IPermissionRegistry, PermissionRegistry>();

// Register Seed Infrastructure
builder.Services.AddScoped<StoreXSeederRunner>();

builder.Services.AddStoreXSeeder<OrganizationSeeder>();
builder.Services.AddStoreXSeeder<IdentityPermissionSeeder>();
builder.Services.AddStoreXSeeder<BootstrapAdminSeeder>();
builder.Services.AddScoped<BranchService>();
builder.Services.AddScoped<IBranchService>(
    serviceProvider => serviceProvider.GetRequiredService<BranchService>());
builder.Services.AddScoped<IBranchLookup>(
    serviceProvider => serviceProvider.GetRequiredService<BranchService>());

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

// Register Health Checks
builder.Services
    .AddHealthChecks()
    .AddDbContextCheck<StoreXDbContext>("database");

var app = builder.Build();
app.UseExceptionHandler();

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

app.Run();

public partial class Program { }
