# StoreX

StoreX is a modular-monolith business management API built with ASP.NET Core and Entity Framework Core.

## Requirements

- .NET SDK 10
- SQL Server (SQL Server Express is suitable for local development)

## Local setup

1. Configure the `StoreX` connection string using user secrets or environment-specific configuration.
2. Configure JWT settings: `Jwt:SecretKey` (at least 32 UTF-8 bytes), `Jwt:Issuer`, and `Jwt:Audience`.
3. Configure bootstrap administrator settings when running the API for the first time.
4. From the repository root, run:

   ```powershell
   dotnet restore .\StoreX.sln
   dotnet build .\StoreX.sln
   dotnet test .\StoreX.sln
   ```

## SQL Server integration tests

Set `STOREX_SQLSERVER_TEST_CONNECTION` to a SQL Server connection string whose initial catalog is `StoreX_IntegrationTests`. The test fixture creates a uniquely named temporary database, applies the current migrations, and drops that temporary database when the fixture is disposed. The existing `StoreX_IntegrationTests` database is not modified.

Example PowerShell:

```powershell
$env:STOREX_SQLSERVER_TEST_CONNECTION = "Server=localhost;Database=StoreX_IntegrationTests;Integrated Security=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
dotnet test .\StoreX.sln
```

Never commit production credentials or signing keys.
