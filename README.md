# QuickKsef

An invoicing app for Polish small businesses, integrated with **KSeF** (Krajowy System e-Faktur, the national e-invoicing system).

Built with ASP.NET Core, SQL Server and Angular.

> 🚧 Work in progress. See [docs/PLAN.md](docs/PLAN.md) for the roadmap and [docs/decisions.md](docs/decisions.md) for design decisions.

## Running locally

Requirements: .NET 10 SDK, Docker.

```bash
cp .env.example .env          # then set your own SQL Server password
docker compose up -d          # starts SQL Server

# Store the connection string outside the repo (use the password from .env)
dotnet user-secrets set "ConnectionStrings:Database"   "Server=localhost,1433;Database=QuickKsef;User Id=sa;Password=<your password>;Encrypt=True;TrustServerCertificate=True"   --project src/QuickKsef.Api

# JWT signing key (any random string of at least 32 characters)
dotnet user-secrets set "Jwt:SigningKey" "<random string>" --project src/QuickKsef.Api

dotnet tool restore           # installs dotnet-ef
dotnet ef database update --project src/QuickKsef.Infrastructure --startup-project src/QuickKsef.Api

dotnet run --project src/QuickKsef.Api
```

Health check: `GET http://localhost:5193/health`

## Tests

```bash
dotnet test
```

Integration tests start their own SQL Server in Docker (Testcontainers), so Docker must be running.
