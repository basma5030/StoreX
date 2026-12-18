# StoreX

StoreX is an ASP.NET Core (.NET 10) Web API built as a **modular monolith**, backed by SQL Server through Entity Framework Core.

Implemented modules:

- **Identity**: users, roles, permissions, JWT access tokens and rotating refresh tokens.
- **Organization**: branches.
- **Catalog**: categories, units, items, prices and price proposals with an approval workflow.

Accounting, Parties and Treasury are scaffolded for future work. See [docs/architecture/module-guide.md](docs/architecture/module-guide.md) for module rules.

## Requirements

- .NET SDK 10 (version pinned in `global.json`)
- SQL Server (local instance, Docker or Azure SQL)

## Configuration

`appsettings.json` contains no secrets. Set the values with user secrets for local development:

```bash
cd src/StoreX.Api
dotnet user-secrets set "ConnectionStrings:StoreX" "Server=localhost;Database=StoreX;Trusted_Connection=True;TrustServerCertificate=True"
dotnet user-secrets set "Jwt:SecretKey" "<at least 32 bytes>"
dotnet user-secrets set "Jwt:Issuer" "StoreX"
dotnet user-secrets set "Jwt:Audience" "StoreX"

# Optional: creates the first Admin when the database has no users yet
dotnet user-secrets set "Identity:BootstrapAdmin:UserName" "admin"
dotnet user-secrets set "Identity:BootstrapAdmin:Email" "admin@example.com"
dotnet user-secrets set "Identity:BootstrapAdmin:DisplayName" "Administrator"
dotnet user-secrets set "Identity:BootstrapAdmin:Password" "<strong password>"
```

Optional settings: `Jwt:ExpirationInMinutes` (default 60), `Jwt:RefreshTokenExpirationInDays` (default 7), and `ReverseProxy:KnownProxies` (trusted proxy IPs for forwarded headers).

## Run

```bash
dotnet run --project src/StoreX.Api
```

The API applies pending migrations and runs the seeders on startup. In Development, the OpenAPI document and the Scalar UI are mapped. Health check: `GET /health`. Sample requests are in `src/StoreX.Api/StoreX.Api.http`.

## Test

```bash
dotnet test
```

SQL Server integration tests are skipped unless `STOREX_SQLSERVER_TEST_CONNECTION` is set to a connection string. CI sets it and runs them against a SQL Server container.

## Migrations

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project src/StoreX.Api --output-dir Infrastructure/Persistence/Migrations
```
